using System;
using System.Collections.Generic;
using System.IO;

namespace XLiveCore
{
    public sealed class XLiveSessionHeader
    {
        public uint SessionId { get; set; }
        public int Channels { get; set; }
        public uint SampleRate { get; set; }
        public int FileCount { get; set; }
        public uint MarkerField { get; set; }
        public uint TotalFrames { get; set; }
        public uint File1Samples { get; set; }
        public string DirectoryPath { get; set; }

        public double DurationSeconds => SampleRate > 0 ? (double)TotalFrames / SampleRate : 0.0;
    }

    public static class XLiveSession
    {
        public static string Hexify(int x) => x >= 0 ? x.ToString("X2") : "";

        public static string SanitizeFileName(string name, string fallback = "Preset")
        {
            if (string.IsNullOrWhiteSpace(name))
                return fallback;
            string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
            return string.IsNullOrEmpty(safe) ? fallback : safe;
        }

        public static bool TryDecodeFatDateTime(uint fatDateTime, out DateTime result)
        {
            try
            {
                int date = (int)((fatDateTime >> 16) & 0xFFFF);
                int time = (int)(fatDateTime & 0xFFFF);
                int year = ((date >> 9) & 0x7F) + 1980;
                int month = (date >> 5) & 0x0F;
                int day = date & 0x1F;
                int hour = (time >> 11) & 0x1F;
                int minute = (time >> 5) & 0x3F;
                int second = (time & 0x1F) * 2;
                result = new DateTime(year, month, day, hour, minute, second);
                return true;
            }
            catch
            {
                result = DateTime.MinValue;
                return false;
            }
        }

        public static string FormatSessionTimestamp(uint fatDateTime)
        {
            return TryDecodeFatDateTime(fatDateTime, out DateTime dt)
                ? dt.ToString("yyyy-MM-dd HH:mm:ss")
                : fatDateTime.ToString("X8");
        }

        public static string FormatSessionFolderName(uint fatDateTime, string fallback = "XLive_Session")
        {
            return TryDecodeFatDateTime(fatDateTime, out DateTime dt)
                ? dt.ToString("yyyy-MM-dd_HHmmss")
                : fallback;
        }

        public static bool TryReadHeader(string filePath, out XLiveSessionHeader header)
        {
            header = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return false;
            try
            {
                using (var br = new BinaryReader(File.OpenRead(filePath)))
                {
                    uint s1 = br.ReadUInt32(); // session (FAT/DOS date-time)
                    uint s2 = br.ReadUInt32(); // channels
                    uint s3 = br.ReadUInt32(); // sample rate
                    if (s2 == 0 || s3 == 0)
                        return false;
                    uint s4 = br.ReadUInt32(); // session again
                    uint s5 = br.ReadUInt32(); // files
                    uint s6 = br.ReadUInt32(); // marker / metadata field
                    uint s7 = br.ReadUInt32(); // total frames
                    uint s8 = br.ReadUInt32(); // total 32-bit sample words in file 1

                    header = new XLiveSessionHeader
                    {
                        SessionId = s1,
                        Channels = (int)s2,
                        SampleRate = s3,
                        FileCount = (int)s5,
                        MarkerField = s6,
                        TotalFrames = s7,
                        File1Samples = s8,
                        DirectoryPath = Path.GetDirectoryName(filePath)
                    };
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static List<string> GetWavFilePaths(string directoryPath, int fileCount, out List<string> missingFiles)
        {
            var found = new List<string>(fileCount);
            missingFiles = new List<string>();
            for (int x = 1; x <= fileCount; x++)
            {
                string fName = Path.Combine(directoryPath, "000000" + Hexify(x) + ".WAV");
                if (File.Exists(fName))
                    found.Add(fName);
                else
                    missingFiles.Add(fName);
            }
            return found;
        }
    }
}
