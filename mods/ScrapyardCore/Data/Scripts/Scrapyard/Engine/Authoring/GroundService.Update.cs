using System;
using Scrapyard.Engine.Planning;

namespace Scrapyard.Engine.Authoring
{
    public sealed partial class GroundService
    {
        private void Fail(Work work, GroundStatus status, string detail = null)
        {
            if (work.Author.Pending != work) return;
            Cancel(work.Author);
            Completed?.Invoke(work.Author.Owner.Id, new GroundReply(work.Request.Number, status, detail));
        }

        private void Sweep(Author author)
        {
            // Keep the serial fence for the session without resolving an idle
            // player's game identity on every simulation update.
            if (author.Kept == null && author.Pending == null && _tick % 60 != 0) return;
            if (!_selection.Allowed(author.Owner))
            {
                Revoke(author.Owner.Id);
                return;
            }
            var work = author.Pending;
            if (author.Kept != null)
            {
                var cause = Loss(author.Kept);
                if (cause != SelectionLoss.None)
                {
                    Drop(author, cause);
                    if (work != null && !work.Picking) Fail(work, GroundStatus.Lost);
                }
            }
            if (work == null || work != author.Pending) return;
            if (work.Picking && Loss(work.Target) != SelectionLoss.None) Fail(work, GroundStatus.Lost);
            else if (_tick > work.Due) Fail(work, GroundStatus.Budget, "Ground request timed out.");
        }

        // Begin each simulation update before taking new picks. An activation
        // or final read reserves this tick's only full mechanical snapshot.
        public void Update()
        {
            if (_closed) return;
            _tick++;
            _snapshot = false;
            Calls = Reductions = 0;
            if (_authors.Count == 0) return;
            _sweep.AddRange(_authors.Values);
            try
            {
                foreach (var author in _sweep)
                {
                    try { Sweep(author); }
                    catch (Exception ex)
                    {
                        Revoke(author.Owner.Id);
                        Fault?.Invoke(ex);
                    }
                }
            }
            finally { _sweep.Clear(); }
            if (_queue.Count == 0) return;
            var work = _queue[0];
            try { Run(work); }
            catch (Exception ex)
            {
                Fail(work, GroundStatus.Failed, "Ground check failed.");
                Fault?.Invoke(ex);
            }
        }

        private void Run(Work work)
        {
            int limit = Limit;
            if (limit <= 0 || (work.Job != null && (work.Limit != limit || work.Burial != _settings.StaticBurial)))
            {
                Fail(work, GroundStatus.Failed, "Ground settings changed.");
                return;
            }
            int calls = limit, reductions = MaxReductions;
            try
            {
                if (work.Job == null || work.Job.Ready)
                {
                    _snapshot = true;
                    if (!Refresh(work, ref calls)) return;
                }
                else if (!work.Job.Current(_planet(work.Job.Anchor.Site)))
                {
                    Fail(work, GroundStatus.Failed, "The planet changed.");
                    return;
                }
                work.Job.Advance(ref calls, ref reductions);
                if (_tick >= work.Due) Fail(work, GroundStatus.Budget, "Ground request timed out.");
            }
            finally
            {
                Calls = limit - calls;
                Reductions = MaxReductions - reductions;
            }
        }

        private bool Refresh(Work work, ref int calls)
        {
            var target = work.Target;
            LivePiece piece;
            LiveGroup group;
            var error = _selection.Refresh(target.Watch, target.Identity, false, out group, out piece);
            if (error != null || !target.Identity.SameMapping(piece))
            {
                if (!work.Picking) Drop(work.Author, SelectionLoss.Changed);
                Fail(work, GroundStatus.Lost, error?.Detail);
                return false;
            }
            GroundTrial trial;
            string failure = GroundTrial.Create(piece, _selection.Content, _settings.StaticBurial, work.Request.Offset, out trial);
            if (failure != null || piece.Moving)
            {
                Fail(work, GroundStatus.Failed, failure ?? "Wait for the grid to stop.");
                return false;
            }
            var planet = _planet(trial.Site);
            if (planet == null || planet.Terrain == null)
            {
                Fail(work, GroundStatus.Failed, "No single planet at this grid.");
                return false;
            }
            if (!Valid(work)) return false;
            if (work.Job != null)
            {
                if (!work.Job.Current(planet) || !work.Job.Anchor.Matches(trial, piece, group, planet, false))
                    Fail(work, GroundStatus.Failed, "Placement changed during the Ground check.");
                else Publish(work, trial, group);
                return false;
            }
            work.Limit = calls;
            work.Burial = _settings.StaticBurial;
            work.Job = new GroundJob();
            failure = work.Job.Start(trial, piece, group, planet, work.Request.Action, target.Anchor,
                target.Fit, ref calls, work.Due - _tick + 1);
            if (failure == null) return true;
            Fail(work, calls == work.Limit ? GroundStatus.Budget : GroundStatus.Failed, failure);
            return false;
        }

        private bool Valid(Work work)
        {
            if (work.Author.Pending != work) return false;
            if (!_selection.Allowed(work.Author.Owner))
            {
                Revoke(work.Author.Owner.Id);
                return false;
            }
            var cause = Loss(work.Target);
            if (cause == SelectionLoss.None) return true;
            if (!work.Picking) Drop(work.Author, cause);
            Fail(work, GroundStatus.Lost);
            return false;
        }

        private void Publish(Work work, GroundTrial trial, LiveGroup group)
        {
            var job = work.Job;
            if (job.Result.Code == StandingFailure.Unreadable || job.Result.Code == StandingFailure.Oversized ||
                job.Result.Code == StandingFailure.Budget)
            {
                Fail(work, job.Result.Code == StandingFailure.Budget ? GroundStatus.Budget : GroundStatus.Failed,
                    job.Result.Failure);
                return;
            }
            WheelSurvey wheels;
            try { wheels = Support.ReadWheels(group, _selection.World.Down(trial.Site), _selection.World); }
            catch (Exception ex)
            {
                wheels = new WheelSurvey { Incomplete = true };
                Fault?.Invoke(ex);
            }
            if (!Valid(work)) return;
            if (!job.Current(_planet(trial.Site)) || work.Limit != Limit || work.Burial != _settings.StaticBurial)
            {
                Fail(work, GroundStatus.Failed, "Ground conditions changed.");
                return;
            }
            var author = work.Author;
            var target = work.Target;
            var old = author.Kept;
            target.Fit = job.Fit;
            target.Anchor = job.Anchor;
            target.Revision = ++_revision;
            author.Kept = target;
            author.Pending = null;
            _queue.Remove(work);
            if (old != null && old != target)
            {
                old.Watch.Stop();
                Invalidated?.Invoke(author.Owner.Id, old.Revision, SelectionLoss.Replaced);
            }
            Completed?.Invoke(author.Owner.Id, new GroundReply(work.Request.Number, GroundStatus.Ready)
            {
                Revision = target.Revision, Planet = job.Anchor.Planet, Identity = target.Identity,
                Fit = job.Fit, Standing = job.Result, Trace = job.Trace, Obstruction = job.Obstruction,
                Wheels = wheels, Offset = trial.Offset, Reused = job.Reused
            });
        }
    }
}
