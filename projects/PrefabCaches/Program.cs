using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using ProtoBuf.Meta;
using VRage;
using VRage.Game;
using VRage.Game.ObjectBuilder;
using VRage.ObjectBuilders.Private;
using VRage.Plugins;
using VRage.Serialization;
using VRage.Utils;

namespace Scrapyard.Workshop
{
    /// <summary>
    /// Writes the binary copy of each prefab file, <c>&lt;file&gt;.sbcB5</c>, as the game does when it
    /// first reads the prefab. It uses the game's own code for it, without starting the game.
    /// The argument is the mod's folder. Exit code 0: all written. 1: one failed, or there was one already.
    /// </summary>
    internal static class Program
    {
        /// <summary>The game's Bin64 folder, which the project file writes into the program.</summary>
        private static readonly string Bin = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(data => data.Key == "SpaceEngineersBin").Value;

        private static int Main(string[] args)
        {
            // The game's libraries aren't copied next to the program, as they load many others.
            AppDomain.CurrentDomain.AssemblyResolve += (sender, wanted) =>
            {
                string file = Path.Combine(Bin, new AssemblyName(wanted.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            try
            {
                if (args.Length != 1 || !Directory.Exists(args[0])) throw new InvalidOperationException("PrefabCaches <folder of the mod>");
                WriteAll(args[0]);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        // Not inlined: a method that names the game's types can only start once they can be found.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteAll(string mod)
        {
            TypeModel model = StartSerializers();
            int written = 0;
            string data = Path.Combine(mod, "Data");
            string[] files = Directory.Exists(data) ? Directory.GetFiles(data, "*", SearchOption.AllDirectories) : new string[0];
            foreach (string file in files.Where(file => file.EndsWith(".sbc", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    MyObjectBuilder_Definitions definitions = Read(file);
                    // The game makes no copy of a file without prefabs.
                    if (definitions.Prefabs == null || definitions.Prefabs.Length == 0) continue;
                    using (var stream = new FileStream(file + "B5", FileMode.CreateNew)) model.Serialize(stream, definitions);
                    written++;
                }
                catch (Exception e)
                {
                    throw new InvalidOperationException("No .sbcB5 for " + file + ": " + e.GetBaseException().Message, e);
                }
            }
            Console.WriteLine(written + " prefab files got their .sbcB5");
        }

        /// <summary>What the game does at its start, as far as reading and writing definitions needs it.</summary>
        private static TypeModel StartSerializers()
        {
            // Some of the game's code writes to the log, which has to be there. It stays closed.
            MyLog.Default = new MyLog();
            MyPlugins.RegisterGameAssemblyFile(Path.Combine(Bin, "SpaceEngineers.Game.dll"));
            MyPlugins.RegisterGameObjectBuildersAssemblyFile(Path.Combine(Bin, "SpaceEngineers.ObjectBuilders.dll"));
            MyPlugins.RegisterSandboxAssemblyFile(Path.Combine(Bin, "Sandbox.Common.dll"));
            MyPlugins.RegisterSandboxGameAssemblyFile(Path.Combine(Bin, "Sandbox.Game.dll"));
            // The game takes the model from its platform, which would also open a window. So it is set here.
            var types = (IProtoTypeModel)Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(Bin, "VRage.Platform.Windows.dll"))
                .GetType("VRage.Platform.Windows.Serialization.DynamicTypeModel", true), true);
            FieldInfo field = typeof(MyObjectBuilderSerializerKeen).GetField("m_typeModel", BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) throw new MissingFieldException(nameof(MyObjectBuilderSerializerKeen), "m_typeModel");
            field.SetValue(null, types);
            MyObjectBuilderSerializerKeen.Serializer = types.Model;
            MyGlobalTypeMetadata.Static.Init(loadSerializersAsync: false);
            return types.Model;
        }

        /// <summary>As the game's <c>DeserializeXML</c>, which writes the reason of a failure only to the log.</summary>
        private static MyObjectBuilder_Definitions Read(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var reader = new MyXmlTextReader(stream, new XmlReaderSettings { CheckCharacters = false }))
                return (MyObjectBuilder_Definitions)MyXmlSerializerManager.GetSerializer(typeof(MyObjectBuilder_Definitions)).Deserialize(reader);
        }
    }
}
