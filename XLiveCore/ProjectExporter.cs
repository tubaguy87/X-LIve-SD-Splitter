using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace XLiveCore
{
    public enum ProjectExportFormat
    {
        None = 0,
        ReaperRpp = 1,
        Fcpxml = 2,
        Ardour = 3
    }

    public static class ProjectExporter
    {
        public static string Export(SplitJob job, SplitSubJob subJob)
        {
            if (job.Targets == null || job.Targets.Length == 0 || job.ProjectExport == ProjectExportFormat.None)
                return null;

            switch (job.ProjectExport)
            {
                case ProjectExportFormat.ReaperRpp:
                    {
                        string path = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".rpp");
                        WriteReaperProject(path, job, subJob);
                        return path;
                    }
                case ProjectExportFormat.Fcpxml:
                    {
                        string path = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".fcpxml");
                        WriteFcpxmlProject(path, job, subJob);
                        return path;
                    }
                case ProjectExportFormat.Ardour:
                    {
                        string path = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".ardour");
                        WriteArdourProject(path, job, subJob);
                        return path;
                    }
                default:
                    return null;
            }
        }

        private static string EscapeRppString(string value) => (value ?? "").Replace("\"", "'");

        private static string EscapeXml(string value) => SecurityElement.Escape(value ?? "");

        public static void WriteReaperProject(string rppPath, SplitJob job, SplitSubJob subJob)
        {
            double lengthSec = (double)subJob.TotalFrames / job.SampleRate;
            using (var sw = new StreamWriter(rppPath, false, Encoding.UTF8))
            {
                sw.WriteLine("<REAPER_PROJECT 0.1 \"6.0\" 0");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "  SAMPLERATE {0} 0 0", job.SampleRate));
                foreach (OutputTarget target in job.Targets)
                {
                    string trackName = EscapeRppString(target.DisplayName);
                    string fileName = EscapeRppString(target.FileName);
                    sw.WriteLine("  <TRACK");
                    sw.WriteLine($"    NAME \"{trackName}\"");
                    sw.WriteLine("    <ITEM");
                    sw.WriteLine("      POSITION 0");
                    sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "      LENGTH {0:0.000000}", lengthSec));
                    sw.WriteLine($"      NAME \"{fileName}\"");
                    sw.WriteLine("      <SOURCE WAVE");
                    sw.WriteLine($"        FILE \"{fileName}\"");
                    sw.WriteLine("      >");
                    sw.WriteLine("    >");
                    sw.WriteLine("  >");
                }
                sw.WriteLine(">");
            }
        }

        public static void WriteFcpxmlProject(string fcpxmlPath, SplitJob job, SplitSubJob subJob)
        {
            string dur = string.Format(CultureInfo.InvariantCulture, "{0}/{1}s", subJob.TotalFrames, job.SampleRate);
            using (var sw = new StreamWriter(fcpxmlPath, false, Encoding.UTF8))
            {
                sw.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                sw.WriteLine("<!DOCTYPE fcpxml>");
                sw.WriteLine("<fcpxml version=\"1.8\">");
                sw.WriteLine("  <resources>");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "    <format id=\"r1\" name=\"AudioOnly\" frameDuration=\"1/{0}s\"/>", job.SampleRate));
                for (int i = 0; i < job.Targets.Length; i++)
                {
                    OutputTarget target = job.Targets[i];
                    string id = "r" + (i + 2);
                    string uri = new Uri(Path.Combine(subJob.OutputDirectory, target.FileName)).AbsoluteUri;
                    sw.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "    <asset id=\"{0}\" name=\"{1}\" src=\"{2}\" start=\"0s\" duration=\"{3}\" hasAudio=\"1\" audioSources=\"1\" audioChannels=\"{4}\" audioRate=\"{5}\"/>",
                        id,
                        EscapeXml(target.DisplayName),
                        EscapeXml(uri),
                        dur,
                        target.ChannelCount,
                        job.SampleRate));
                }
                sw.WriteLine("  </resources>");
                sw.WriteLine("  <library>");
                sw.WriteLine($"    <event name=\"{EscapeXml(subJob.SessionBaseName)}\">");
                sw.WriteLine($"      <project name=\"{EscapeXml(subJob.SessionBaseName)}\">");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "        <sequence format=\"r1\" duration=\"{0}\" audioRate=\"{1}\">", dur, job.SampleRate));
                sw.WriteLine("          <spine>");
                if (job.Targets.Length > 0)
                {
                    OutputTarget first = job.Targets[0];
                    sw.WriteLine($"            <asset-clip name=\"{EscapeXml(first.DisplayName)}\" ref=\"r2\" offset=\"0s\" start=\"0s\" duration=\"{dur}\">");
                    for (int i = 1; i < job.Targets.Length; i++)
                    {
                        OutputTarget target = job.Targets[i];
                        sw.WriteLine($"              <asset-clip name=\"{EscapeXml(target.DisplayName)}\" ref=\"r{i + 2}\" lane=\"{-i}\" offset=\"0s\" start=\"0s\" duration=\"{dur}\"/>");
                    }
                    sw.WriteLine("            </asset-clip>");
                }
                sw.WriteLine("          </spine>");
                sw.WriteLine("        </sequence>");
                sw.WriteLine("      </project>");
                sw.WriteLine("    </event>");
                sw.WriteLine("  </library>");
                sw.WriteLine("</fcpxml>");
            }
        }

        public static void WriteArdourProject(string ardourPath, SplitJob job, SplitSubJob subJob)
        {
            using (var sw = new StreamWriter(ardourPath, false, Encoding.UTF8))
            {
                sw.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "<Session version=\"7000\" name=\"{0}\" sample-rate=\"{1}\">", EscapeXml(subJob.SessionBaseName), job.SampleRate));
                sw.WriteLine("  <Sources>");
                for (int i = 0; i < job.Targets.Length; i++)
                {
                    OutputTarget target = job.Targets[i];
                    sw.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "    <Source name=\"{0}\" type=\"audio\" id=\"{1}\" channel=\"0\" origin=\"{2}\"/>",
                        EscapeXml(target.FileName),
                        100 + i,
                        EscapeXml(target.FileName)));
                }
                sw.WriteLine("  </Sources>");
                sw.WriteLine("  <Routes>");
                for (int i = 0; i < job.Targets.Length; i++)
                {
                    OutputTarget target = job.Targets[i];
                    sw.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "    <Route id=\"{0}\" name=\"{1}\" default-type=\"audio\" active=\"1\" audio-channels=\"{2}\"/>",
                        200 + i,
                        EscapeXml(target.DisplayName),
                        target.ChannelCount));
                }
                sw.WriteLine("  </Routes>");
                sw.WriteLine("  <Playlists>");
                for (int i = 0; i < job.Targets.Length; i++)
                {
                    OutputTarget target = job.Targets[i];
                    sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "    <Playlist id=\"{0}\" name=\"{1}\" type=\"audio\">", 300 + i, EscapeXml(target.DisplayName)));
                    sw.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "      <Region id=\"{0}\" name=\"{1}\" type=\"audio\" start=\"0\" length=\"{2}\" position=\"0\" source-0=\"{3}\"/>",
                        400 + i,
                        EscapeXml(target.DisplayName),
                        subJob.TotalFrames,
                        100 + i));
                    sw.WriteLine("    </Playlist>");
                }
                sw.WriteLine("  </Playlists>");
                sw.WriteLine("</Session>");
            }
        }
    }
}
