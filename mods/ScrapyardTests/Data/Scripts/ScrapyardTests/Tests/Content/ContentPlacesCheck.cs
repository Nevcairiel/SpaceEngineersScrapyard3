using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Looks at every place whether each structure of the mod under check could stand there,
    /// and writes to Places.txt in the mod's storage at how many it can and what is wrong at
    /// the others. Nothing is spawned. The script judges a structure that stands nowhere.
    /// </summary>
    public sealed class ContentPlacesCheck : IGameTest
    {
        private const string PlacesFile = "Places.txt";

        // The work of one update, in milliseconds.
        private const double MostWork = 40;

        private readonly ContentRequest _request;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly StringBuilder _text = new StringBuilder();
        private readonly CheckPlace[] _places = new CheckPlace[CheckPlaces.Count];
        private readonly MapFrame[] _frames = new MapFrame[CheckPlaces.Count];
        private CheckWorld _world;
        private int[] _failures;
        private int _structure, _place;

        public ContentPlacesCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-places"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            if (_world == null)
            {
                _world = CheckWorld.Open(_request, out context.Message);
                if (_world == null)
                    return GameTestStatus.Failed;

                for (int i = 0; i < CheckPlaces.Count; i++)
                {
                    _places[i] = CheckPlaces.At(i, CheckPlaces.Count);
                    _frames[i] = new MapFrame(_world.Terrain, _world.Site(_places[i]));
                }
            }

            _clock.Restart();
            while (_structure < _world.Structures.Count)
            {
                if (_clock.Elapsed.TotalMilliseconds > MostWork)
                    return GameTestStatus.Running;
                Look(_world.Structures[_structure]);
            }

            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(PlacesFile, typeof(ContentPlacesCheck)))
                writer.Write(_text.ToString());
            return GameTestStatus.Passed;
        }

        // One structure at one place.
        private void Look(StructureDef structure)
        {
            if (_place == 0)
                _failures = new int[Enum.GetValues(typeof(StandingFailure)).Length];

            Standing standing = PieceStand.At(_world.Terrain, _frames[_place], structure, Vector2D.Zero, Headings.FromDegrees((float)_places[_place].Heading), false);
            _failures[(int)standing.Code]++;
            if (++_place < CheckPlaces.Count)
                return;

            _text.Append(CheckLines.Places(_request.Mod, structure, _failures)).Append('\n');
            _place = 0;
            _structure++;
        }
    }
}
