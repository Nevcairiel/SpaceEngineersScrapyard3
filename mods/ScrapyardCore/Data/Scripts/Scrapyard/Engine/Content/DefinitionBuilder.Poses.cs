using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // The ways a structure can lie, written on it or on its profile.
    public static partial class DefinitionBuilder
    {
        // False after an error. Null when no pose is written, so that the profile is asked.
        private static bool Poses(List<PoseXml> xml, Where at, ContentLog log, out List<PoseDef> poses)
        {
            poses = null;
            if (xml.Count == 0)
                return true;

            bool ok = true;
            poses = new List<PoseDef>();
            for (int i = 0; i < xml.Count; i++)
            {
                string which = "pose " + (i + 1) + ": ";
                var pose = new PoseDef { Number = i + 1 };
                bool read = true;
                pose.Roll = Fields.Roll.Read(xml[i].Roll, at, log, ref read, which);
                pose.Pitch = Fields.Pitch.Read(xml[i].Pitch, at, log, ref read, which);
                pose.Yaw = Fields.PoseYaw.Read(xml[i].Yaw, at, log, ref read, which);
                pose.Weight = Fields.Weight.Read(xml[i].Weight, at, log, ref read, which);
                ok &= read;
                if (read && !(pose.Weight > 0))
                    log.Warning(at, which + "its Weight is 0, so the piece never lies that way");
                else if (read)
                    poses.Add(pose);
            }

            if (ok && poses.Count == 0)
            {
                log.Error(at, "none of its poses has a Weight above 0");
                ok = false;
            }

            return ok;
        }
    }
}
