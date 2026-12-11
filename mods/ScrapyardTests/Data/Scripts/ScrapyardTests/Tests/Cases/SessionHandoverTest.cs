using System;
using System.Globalization;
using Sandbox.ModAPI;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The first half of the proof that the run's second session is on the world the first
    /// one saved: notes a number outside the world and sets it as a variable of the world.
    /// It does not save: the last case of the session, half-cluster-saved, makes the one save,
    /// so this case comes before it.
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
