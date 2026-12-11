using System;
using System.Globalization;
using Sandbox.ModAPI;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The first half of the proof that the run's second session is on the world the first
    /// one saved: notes a number outside the world, sets it as a variable of the world, and
    /// saves the world. It is the last case of the first session, and makes its one save.
    /// </summary>
    public sealed class SessionHandoverSaveTest : IGameTest
    {
        public const string NoteName = "session-handover";
        public const string VariableName = "ScrapyardTests.SessionHandover";

        public string Name
        {
            get { return "session-handover-save"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            string number = new Random().Next().ToString(CultureInfo.InvariantCulture);
            SessionNotes.Set(NoteName, number);
            MyAPIGateway.Utilities.SetVariable(VariableName, number);

            // Saves before it returns (run, phase 7 task 1), so the run may end the server
            // as soon as this session's result is written.
            if (!MyAPIGateway.Session.Save())
            {
                context.Message = "Session.Save() returned false";
                return GameTestStatus.Failed;
            }

            return GameTestStatus.Passed;
        }
    }

    /// <summary>
    /// The second half: the world that was loaded holds the variable with the number the
    /// first session noted.
    /// </summary>
    public sealed class SessionHandoverLoadTest : IGameTest
    {
        public string Name
        {
            get { return "session-handover-load"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            string noted = SessionNotes.Get(SessionHandoverSaveTest.NoteName);
            if (noted == null)
            {
                context.Message = "the first session noted no number";
                return GameTestStatus.Failed;
            }

            string saved;
            if (!MyAPIGateway.Utilities.GetVariable(SessionHandoverSaveTest.VariableName, out saved))
            {
                context.Message = "the world has no variable " + SessionHandoverSaveTest.VariableName;
                return GameTestStatus.Failed;
            }

            if (saved != noted)
            {
                context.Message = "the world's variable is " + saved + ", the first session noted " + noted;
                return GameTestStatus.Failed;
            }

            return GameTestStatus.Passed;
        }
    }
}
