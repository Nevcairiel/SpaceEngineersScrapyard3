using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace GroundProbe
{
    // Compiled into the suite only. Game and offline tests use the same cases.
    public static class ProbeProof
    {
        private static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException(why);
        }
        private static Job Run(Snapshot s, float offset)
        {
            var job = new Job(new Meter(new Plane(s.Planet == -2)),Fit.Copy(s.Def,offset),s.Site,s.Facing);
            while (!job.Advance()) Require(job.Ticks <= 20,"work");
            return job;
        }
        public static void Transitions()
        {
            for (int row = 0; row < Fixtures.End; row++)
                Require(Fixtures.Offset(row,6,-2.055f) == Fixtures.Offset(row,7,-2.055f),"Copy offset " + row);
            foreach (bool vehicle in new[] {false,true})
            {
                var s = Fixtures.Synthetic(vehicle);
                Job zero = Run(s,0);
                Require(zero.Fresh.Value.Samples == (vehicle ? 10 : 37),"zero trace");
                var f = zero.Result;
                var frame = Basis.Read(new Meter(new Plane(vehicle)),s.Site,s.Facing);
                var forced = new Job(new Meter(new Plane(vehicle)),Fit.Copy(s.Def,0),s.Site,s.Facing,frame);
                Require(forced.Advance() && forced.Map.Digest == zero.Map.Digest,"axes");
                for (int step=0; step<8; step++)
                {
                    float value = Fixtures.Offset(vehicle ? 21 : 20,step,s.Def.GroundOffset);
                    var again = Run(s,value);
                    var r = f.Evaluate(s.Def,value);
                    Require(r.Hash == again.Fresh.Hash && r.Value.Failure == again.Fresh.Value.Failure,"trial mismatch");
                    if (vehicle) Require(r.Valid == (value >= 8.75f) && r.Value.Samples == 10,"reach");
                    else
                    {
                        Require(r.Valid == (value >= -0.75f),"burial");
                        Require(r.Value.Samples == (step == 0 ? 19 : step == 1 ? 28 : 37),"early stop");
                    }
                }
            }
            Require(Bits.Step(-0.3f,1) == -0.05f && Bits.Step(0.2f,-1) == -0.05f,"quarter step");
            bool refused = false;
            try { Bits.Step(16777216,1); }
            catch (Exception) { refused = true; }
            Require(refused,"inexact step accepted");
        }

        public static string Packets()
        {
            var s = Fixtures.Synthetic(false);
            s.Def = Fixtures.Box(50,5,50,true);
            s.Name = s.Label = new string((char)0x4e00,64);
            s.Reference = 1;
            s.Members = new long[64];
            for (int i=0; i<64; i++) s.Members[i] = i+1;
            s.Wheels = 8; s.Marks = new Mark[8];
            for (int i=0; i<8; i++) s.Marks[i] = new Mark { Wheel = i+2, Kind = 1, Floor = 200+i };
            for (int i=0; i<63; i++) s.Def.Piece.Grids.Add(new GridMeasure { Blocks = 1, Box =
                new BoundingBox(new Vector3(1,2,1),new Vector3(2,3,2)) });
            s.Frame = Basis.Read(new Meter(new Plane()),s.Site,s.Facing);
            var zero = Run(s,0);
            s.Cache = zero.Result; s.Drawing = zero.Result.Trace; s.Answer = zero.Fresh;
            var p = new Packet { Run = Guid.NewGuid(), Session = Guid.NewGuid(), Data = s, Action = Op.Result, Mode = Arm.D };
            var bytes = Wire.Encode(p);
            int geometry = bytes.Length;
            var q = Wire.Decode(bytes);
            Require(q != null && q.Data.Def.Piece.Grids.Count == 63 && q.Data.Name == s.Name &&
                q.Data.Marks.Length == 8 && q.Data.Members.Length == 64,"geometry loss");
            var cut = new byte[bytes.Length-1];
            Buffer.BlockCopy(bytes,0,cut,0,cut.Length);
            Require(Wire.Decode(cut)==null && Wire.Decode(new byte[4097])==null,"truncation");
            var extra = new byte[bytes.Length+1];
            Buffer.BlockCopy(bytes,0,extra,0,bytes.Length);
            Require(Wire.Decode(extra)==null,"trailing");
            bytes[4]++;
            Require(Wire.Decode(bytes)==null,"version");
            p.Mode = Arm.B;
            int answer = Wire.Encode(p).Length;
            var blocked = Run(s,-5);
            s.Answer = blocked.Fresh;
            s.Drawing = blocked.Result.Trace;
            foreach (var arm in new[] { Arm.A, Arm.B, Arm.C, Arm.D })
            {
                p.Step = arm == Arm.A || arm == Arm.B ? 0 : 7;
                p.Mode = arm;
                p.Offset = -5;
                bytes = Wire.Encode(p);
                q = Wire.Decode(bytes);
                Require(bytes.Length == answer+24 && s.Drawing.Count == 64 && q != null &&
                    q.Data.Answer.Peak.HasValue && q.Data.Answer.Rule == 4,"maximum obstruction");
                CompareAnswer(s,q.Data);
            }
            s.Answer = zero.Fresh;
            s.Drawing = zero.Result.Trace;
            p.Offset = 0;
            p.Step = 0;
            p.Mode = Arm.C;
            bytes = Host.Pack(p);
            Require(p.Fallback && Wire.Decode(bytes).Fallback && bytes.Length == answer,"large cache fallback");
            s.Members = new long[] {1}; s.Marks = new Mark[0]; s.Wheels = 0;
            s.Name = s.Label = "";
            p.Fallback = false;
            bytes = Host.Pack(p);
            q = Wire.Decode(bytes);
            Require(!q.Fallback && q.Data.Cache.Evaluate(q.Data.Def,-3).Hash == Run(s,-3).Fresh.Hash,"cache loss");
            s.Name = new string((char)0x4e00,65);
            bool tooLong = false;
            try { Wire.Encode(p); } catch (InvalidOperationException) { tooLong = true; }
            Require(tooLong,"long label");
            s.Name = "";
            s.Def.Piece.Grids.Add(s.Def.Piece.Grids[0]);
            p.Mode = Arm.D;
            bool tooMany = false;
            try { Wire.Encode(p); } catch (InvalidOperationException) { tooMany = true; }
            Require(tooMany,"extra rectangle");
            p.Mode = Arm.B;
            Require(Wire.Decode(Wire.Encode(p)) != null,"B fallback");
            s.Def.MinimumBurial = -1;
            bool failed = false;
            try { Wire.Encode(p); } catch (Exception) { failed = true; }
            Require(failed,"negative burial");
            return "maxGeometry=" + geometry + " maxAnswer=" + (answer+24) + " cache63=" + bytes.Length + " fullCache=B";
        }

        private static void CompareAnswer(Snapshot sent, Snapshot received)
        {
            var a = sent.Answer;
            var b = received.Answer;
            Require(a.Rule == b.Rule && a.Masked == b.Masked && a.Stop == b.Stop && a.Low == b.Low &&
                a.High == b.High && a.Peak == b.Peak && a.Hash == b.Hash,"answer status");
            var x = a.Value;
            var y = b.Value;
            Require(x.Low == y.Low && x.High == y.High && x.Slope == y.Slope && x.Bottom == y.Bottom &&
                x.World.Translation == y.World.Translation && x.World.Forward == y.World.Forward &&
                x.World.Up == y.World.Up && x.Samples == y.Samples,"answer placement");
            var before = sent.Drawing;
            var after = received.Drawing;
            Require(before.Low == after.Low && before.High == after.High && before.Count == after.Count,"drawing");
            for (int i=0; i<before.Count; i++)
                Require(Vector3D.Distance(before.Points[i],after.Points[i]) < 0.0001,"drawing point");
        }

        public static void Delivery()
        {
            var s = Fixtures.Synthetic(true);
            var r = Run(s,8.75f).Fresh;
            var bad = Run(s,8.5f).Fresh;
            var p = new Packet { Offset=8.75f, Action=Op.Result, Step=7, Data=new Snapshot { Answer=r } };
            var sink = new Sink();
            int draft = sink.Change(bad);
            Require(!sink.Deliver(draft,8.75f,p,true) && sink.Review && sink.Writes==0,"server acceptance");
            Require(sink.Deliver(draft+1,8.75f,p,true) && sink.Writes==1,"confirmation");
            draft = sink.Change(r);
            p.Data.Answer = bad;
            Require(!sink.Deliver(draft,8.75f,p,true) && !sink.Deliver(draft+1,8.75f,p,true),"server refusal");
            p.Data.Answer = r;
            var wrong = Run(s,8.75f).Fresh;
            wrong.Value.Bottom += 1;
            draft = sink.Change(wrong);
            Require(!sink.Deliver(draft,8.75f,p,true) && sink.Review,"height");
            draft = sink.Change(r);
            Require(!sink.Deliver(draft,8.75f,p,false),"lost binding");
            sink.Change(r);
            Require(!sink.Deliver(draft,8.75f,p,true) && sink.Writes==1,"late reply");
            Require(Reading.Near(MatrixD.Identity,MatrixD.CreateRotationY(0.00174)) &&
                !Reading.Near(MatrixD.Identity,MatrixD.CreateRotationY(0.00176)),"rotation");
            Require(Reading.Near(MatrixD.Identity,MatrixD.CreateTranslation(0.019,0,0)) &&
                !Reading.Near(MatrixD.Identity,MatrixD.CreateTranslation(0.021,0,0)),"motion");
            var book = new Schedule(Guid.NewGuid(),Guid.NewGuid(),1);
            var client = new Schedule(book.Run,book.Session,1);
            var item = client.Make(Op.Ask);
            Require(Wire.Encode(item).Length == Wire.Envelope,"envelope");
            var wrongSession = item.Reply(Op.Ask);
            wrongSession.Session = Guid.NewGuid();
            Require(!book.Accept(wrongSession) && book.Accept(item) && !book.Accept(item),"ticket replay");
        }

        public static void Queue()
        {
            var line = new Backlog();
            Require(!line.Admit(8) && line.Admit(7),"Busy");
            while (!line.Pump()) Require(line.Ticks <= 21,"queue stalled");
            Require(line.Ticks==21 && line.Calls==3717 && line.Reductions==3703,"queue budget");
        }

        public static void Endpoints()
        {
            var owner = new object();
            bool present = true, done = false;
            int samples = 0, detached = 0;
            Guest guest = null;
            Func<long,Meter> map = id => new Meter(new Plane(id == -2));
            var host = new Host { Authorized = id => id == 1 ? owner : null, Log = line => {},
                Pick = (row,fresh) => Fixtures.Synthetic(Fixtures.Fixture(row)%2 == 1),
                StillBound = () => present, Terrain = map,
                Send = (id,data) => guest.Receive(Wire.Decode(data),data.Length) };
            guest = new Guest { Map = map, Access = () => true, Current = () => true,
                Bind = s => {}, Unbind = () => detached++,
                Log = line => { if (line.StartsWith("sample ",StringComparison.Ordinal)) samples++; },
                Notice = line => { if (line.StartsWith("Probe complete",StringComparison.Ordinal)) done = true; },
                Send = data => host.Receive(1,Wire.Decode(data)) };
            int pinned = 0;
            host.Pin = index => { Require(index == pinned,"pin order"); pinned++; };
            guest.Start(2);
            host.Tick();
            Require(pinned == 1 && samples == 0,"first setup tick");
            guest.Close("cancel start");
            Require(!host.Running && !guest.Running,"pending start");
            guest.Start(2);
            pinned = 0;
            for (int i=0; i<4; i++)
            {
                host.Tick(); guest.Tick(16);
                Require(pinned == i+1 && samples == 0,"setup before dispatch");
            }
            host.Pin = null;
            for (int i=0; guest.Running && i<9000; i++) { host.Tick(); guest.Tick(16); }
            Require(done && !host.Running && guest.Failures == 0 && samples == 256,"loop " + samples);
            guest.Start(2);
            guest.Tick(16); guest.Tick(16);
            guest.Close("cancel");
            Require(!host.Running && !guest.Running && detached > 0,"cancel");
            guest.Start(2);
            guest.Tick(16); guest.Tick(16);
            present = false;
            host.Tick();
            Require(!host.Running && !guest.Running,"lost");
            present = true;
            guest.Start(2);
            guest.Tick(16); guest.Tick(16);
            host.Tick();
            guest.Current = () => false;
            guest.Tick(16);
            Require(!host.Running && !guest.Running && samples == 256,"missing guest grid");
            guest.Current = () => true;
            guest.Start(2);
            guest.Tick(16); guest.Tick(16);
            owner = new object();
            host.Authorized = id => null;
            host.Tick();
            guest.Close("disconnected");
            Require(!host.Running && !guest.Running,"disconnect");
        }

        public static void MissingMap()
        {
            var shot = Fixtures.Synthetic(false);
            shot.Def.Piece.Grids[0].Box = new BoundingBox(new Vector3(-2000,0,-2000),new Vector3(2000,1,2000));
            var job = new Job(new Meter(new Plane()),Fit.Copy(shot.Def,0),shot.Site,shot.Facing);
            bool refused = false;
            try { job.Advance(); } catch (InvalidOperationException) { refused = true; }
            Require(refused && job.Result.State == Terminal.Oversized,"partial fit escaped");
            var b = new Basis { Step=5, Witness=new[] { Vector3D.Up*500,Vector3D.Up*450,Vector3D.Right*500,Vector3D.Right*455 } };
            foreach (double radius in new[] { 450d,500d })
            {
                var meter = new Meter(new Sphere { Radius=radius, SampleStep=5 });
                Require(b.Mismatch(meter) != null,"sphere accepted");
            }
        }
    }
}
