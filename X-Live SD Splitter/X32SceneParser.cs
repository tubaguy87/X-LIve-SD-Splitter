using System;
using System.Collections.Generic;
using System.IO;

namespace X_Live_SD_Splitter
{
    internal sealed class X32SceneSummary
    {
        public string FilePath { get; set; }
        public string SceneName { get; set; }
        public string Notes { get; set; }
        public string FolderLabel { get; set; }
        public string FileName { get; set; }
    }

    internal sealed class X32SceneResult
    {
        public string SceneName { get; set; }
        public string CardRoutingSummary { get; set; }
        public string[] CardChannelNames { get; set; }
        public int NamedChannelCount { get; set; }
    }

    internal static class X32SceneParser
    {
        public static List<X32SceneSummary> ScanFolder(string rootFolder)
        {
            var results = new List<X32SceneSummary>();
            if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
                return results;

            var files = new List<string>();
            try
            {
                files.AddRange(Directory.GetFiles(rootFolder, "console.bak", SearchOption.AllDirectories));
                files.AddRange(Directory.GetFiles(rootFolder, "*.scn", SearchOption.AllDirectories));
            }
            catch
            {
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                string dir = Path.GetDirectoryName(file) ?? "";
                string folderLabel = GetBackupFolderLabel(rootFolder, dir);

                if (string.Equals(fileName, "console.bak", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(new X32SceneSummary
                    {
                        FilePath = file,
                        SceneName = "[Console Backup]",
                        Notes = "Active console state",
                        FolderLabel = folderLabel,
                        FileName = fileName
                    });
                    continue;
                }

                string sceneName = Path.GetFileNameWithoutExtension(file);
                string notes = "";
                try
                {
                    using (var sr = new StreamReader(file))
                    {
                        string firstLine = sr.ReadLine();
                        if (!string.IsNullOrWhiteSpace(firstLine) && firstLine.TrimStart().StartsWith("#"))
                        {
                            List<string> hdr = Tokenize(firstLine.Trim());
                            if (hdr.Count >= 2 && !string.IsNullOrWhiteSpace(hdr[1]))
                                sceneName = hdr[1].Trim();
                            if (hdr.Count >= 3 && !string.IsNullOrWhiteSpace(hdr[2]))
                                notes = hdr[2].Trim();
                        }
                    }
                }
                catch
                {
                }

                results.Add(new X32SceneSummary
                {
                    FilePath = file,
                    SceneName = sceneName,
                    Notes = notes,
                    FolderLabel = folderLabel,
                    FileName = fileName
                });
            }

            return results;
        }

        private static string GetBackupFolderLabel(string rootFolder, string fileDir)
        {
            if (string.IsNullOrEmpty(fileDir))
                return "";
            string normRoot = rootFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normDir = fileDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(normRoot, normDir, StringComparison.OrdinalIgnoreCase))
                return Path.GetFileName(normDir);
            if (normDir.StartsWith(normRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                string rel = normDir.Substring(normRoot.Length + 1);
                string suffix = Path.DirectorySeparatorChar + "Show_Scenes_Snippets";
                if (rel.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    rel = rel.Substring(0, rel.Length - suffix.Length);
                return rel;
            }
            return Path.GetFileName(normDir);
        }

        public static X32SceneResult Parse(string filePath)
        {
            string[] lines = File.ReadAllLines(filePath);
            string sceneName = Path.GetFileNameWithoutExtension(filePath);

            string[] routingIn = new string[] { "AN1-8", "AN9-16", "AN17-24", "AN25-32", "AUX1-4" };
            string[] routingCard = new string[] { "AN1-8", "AN9-16", "AN17-24", "AN25-32" };
            int[] userIn = new int[32];
            int[] userOut = new int[48];
            bool[] chLink = new bool[16];

            string[] chNames = new string[32];
            int[] chSources = new int[32];
            for (int i = 0; i < 32; i++)
                chSources[i] = i + 1;

            string[] auxNames = new string[8];
            string[] busNames = new string[16];
            string[] mtxNames = new string[6];
            string mainStName = "Main";
            string mainMonoName = "Main M/C";

            int[] outMainSrc = new int[16];
            int[] outP16Src = new int[16];

            foreach (string rawLine in lines)
            {
                if (string.IsNullOrWhiteSpace(rawLine))
                    continue;
                string line = rawLine.Trim();

                if (line.StartsWith("#"))
                {
                    List<string> hdr = Tokenize(line);
                    if (hdr.Count >= 2 && !string.IsNullOrWhiteSpace(hdr[1]))
                        sceneName = hdr[1].Trim();
                    continue;
                }

                if (!line.StartsWith("/"))
                    continue;

                List<string> tokens = Tokenize(line);
                if (tokens.Count < 2)
                    continue;

                string path = tokens[0];

                if (path == "/config/routing/IN" && tokens.Count >= 5)
                {
                    for (int i = 0; i < 4; i++)
                        routingIn[i] = tokens[i + 1];
                    if (tokens.Count >= 6)
                        routingIn[4] = tokens[5];
                }
                else if (path == "/config/routing/CARD" && tokens.Count >= 5)
                {
                    for (int i = 0; i < 4; i++)
                        routingCard[i] = tokens[i + 1];
                }
                else if (path == "/config/userrout/in")
                {
                    for (int i = 0; i < 32 && i + 1 < tokens.Count; i++)
                    {
                        int v;
                        if (int.TryParse(tokens[i + 1], out v))
                            userIn[i] = v;
                    }
                }
                else if (path == "/config/userrout/out")
                {
                    for (int i = 0; i < 48 && i + 1 < tokens.Count; i++)
                    {
                        int v;
                        if (int.TryParse(tokens[i + 1], out v))
                            userOut[i] = v;
                    }
                }
                else if (path == "/config/chlink")
                {
                    for (int i = 0; i < 16 && i + 1 < tokens.Count; i++)
                        chLink[i] = string.Equals(tokens[i + 1], "ON", StringComparison.OrdinalIgnoreCase);
                }
                else if (path.StartsWith("/ch/") && path.EndsWith("/config"))
                {
                    int idx = ParseIndex(path, 4, 2) - 1;
                    if (idx >= 0 && idx < 32)
                    {
                        chNames[idx] = (tokens[1] ?? "").Trim();
                        if (tokens.Count >= 5)
                        {
                            int src;
                            if (int.TryParse(tokens[4], out src))
                                chSources[idx] = src;
                        }
                    }
                }
                else if (path.StartsWith("/auxin/") && path.EndsWith("/config"))
                {
                    int idx = ParseIndex(path, 7, 2) - 1;
                    if (idx >= 0 && idx < 8)
                        auxNames[idx] = (tokens[1] ?? "").Trim();
                }
                else if (path.StartsWith("/bus/") && path.EndsWith("/config"))
                {
                    int idx = ParseIndex(path, 5, 2) - 1;
                    if (idx >= 0 && idx < 16)
                        busNames[idx] = (tokens[1] ?? "").Trim();
                }
                else if (path.StartsWith("/mtx/") && path.EndsWith("/config"))
                {
                    int idx = ParseIndex(path, 5, 2) - 1;
                    if (idx >= 0 && idx < 6)
                        mtxNames[idx] = (tokens[1] ?? "").Trim();
                }
                else if (path == "/main/st/config")
                {
                    string n = (tokens[1] ?? "").Trim();
                    if (n.Length > 0) mainStName = n;
                }
                else if (path == "/main/m/config")
                {
                    string n = (tokens[1] ?? "").Trim();
                    if (n.Length > 0) mainMonoName = n;
                }
                else if (path.StartsWith("/outputs/main/") && path.Length == 16)
                {
                    int idx = ParseIndex(path, 14, 2) - 1;
                    int src;
                    if (idx >= 0 && idx < 16 && int.TryParse(tokens[1], out src))
                        outMainSrc[idx] = src;
                }
                else if (path.StartsWith("/outputs/p16/") && path.Length == 15)
                {
                    int idx = ParseIndex(path, 13, 2) - 1;
                    int src;
                    if (idx >= 0 && idx < 16 && int.TryParse(tokens[1], out src))
                        outP16Src[idx] = src;
                }
            }

            // Append L / R to stereo-linked channels that share the exact same name without L/R
            for (int pair = 0; pair < 16; pair++)
            {
                if (!chLink[pair]) continue;
                int left = pair * 2;
                int right = left + 1;
                string ln = chNames[left] ?? "";
                string rn = chNames[right] ?? "";
                if (ln.Length > 0 && string.Equals(ln, rn, StringComparison.OrdinalIgnoreCase) && !EndsWithLR(ln))
                {
                    chNames[left] = ln + " L";
                    chNames[right] = rn + " R";
                }
            }

            // Map each input slot (1..32) and aux slot (33..38) to its physical source ID
            // Physical IDs: 1..32=AN, 33..80=A, 81..128=B, 129..160=CARD, 161..166=AUX1..6
            int[] inSlotPhysical = new int[38];
            for (int blk = 0; blk < 4; blk++)
            {
                int[] phys = ResolveInputBlockToPhysical(routingIn[blk], userIn);
                for (int i = 0; i < 8; i++)
                    inSlotPhysical[blk * 8 + i] = phys[i];
            }
            int[] auxRemapPhys = ResolveAuxRemapToPhysical(routingIn[4]);
            for (int i = 0; i < 4; i++)
                inSlotPhysical[32 + i] = auxRemapPhys[i];
            inSlotPhysical[36] = 165; // Aux 5
            inSlotPhysical[37] = 166; // Aux 6

            // Reverse map: physical source ID -> channel name (prefer first named main channel 1..32 using it)
            var physicalToChannelName = new Dictionary<int, string>();
            for (int ch = 0; ch < 32; ch++)
            {
                string name = chNames[ch];
                if (string.IsNullOrEmpty(name))
                    continue;
                int src = chSources[ch];
                if (src >= 1 && src <= 38)
                {
                    int physId = inSlotPhysical[src - 1];
                    if (physId > 0 && !physicalToChannelName.ContainsKey(physId))
                        physicalToChannelName[physId] = name;
                }
            }

            // Resolve CARD 1..32
            string[] cardNames = new string[32];
            int namedCount = 0;
            for (int blk = 0; blk < 4; blk++)
            {
                string blockName = routingCard[blk] ?? "";
                for (int i = 0; i < 8; i++)
                {
                    int cardCh = blk * 8 + i;
                    string resolved = ResolveCardSlot(
                        blockName,
                        i,
                        userIn,
                        userOut,
                        physicalToChannelName,
                        chNames,
                        auxNames,
                        busNames,
                        mtxNames,
                        mainStName,
                        mainMonoName,
                        outMainSrc,
                        outP16Src);

                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        cardNames[cardCh] = (cardCh + 1).ToString("D2") + "-" + resolved.Trim();
                        namedCount++;
                    }
                    else
                    {
                        cardNames[cardCh] = (cardCh + 1).ToString("D2") + "-";
                    }
                }
            }

            return new X32SceneResult
            {
                SceneName = sceneName,
                CardRoutingSummary = string.Join(" ", routingCard),
                CardChannelNames = cardNames,
                NamedChannelCount = namedCount
            };
        }

        private static string ResolveCardSlot(
            string blockName,
            int slotOffset,
            int[] userIn,
            int[] userOut,
            Dictionary<int, string> physicalToChannelName,
            string[] chNames,
            string[] auxNames,
            string[] busNames,
            string[] mtxNames,
            string mainStName,
            string mainMonoName,
            int[] outMainSrc,
            int[] outP16Src)
        {
            if (string.IsNullOrEmpty(blockName))
                return "";

            if (blockName == "OUT1-8")
                return ResolveOutputSourceId(outMainSrc[slotOffset], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (blockName == "OUT9-16")
                return ResolveOutputSourceId(outMainSrc[8 + slotOffset], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (blockName == "P161-8")
                return ResolveOutputSourceId(outP16Src[slotOffset], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (blockName == "P169-16")
                return ResolveOutputSourceId(outP16Src[8 + slotOffset], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (blockName == "AUX/CR" || blockName == "AUX/TB" || blockName == "AUX1-6/Mon")
            {
                if (slotOffset < 6)
                {
                    string chMapped;
                    if (physicalToChannelName.TryGetValue(161 + slotOffset, out chMapped))
                        return chMapped;
                    return !string.IsNullOrEmpty(auxNames[slotOffset]) ? auxNames[slotOffset] : ("Aux " + (slotOffset + 1));
                }
                return slotOffset == 6 ? "Mon L" : "Mon R";
            }
            if (blockName.StartsWith("UOUT", StringComparison.OrdinalIgnoreCase))
            {
                int start = ParseBlockStart(blockName);
                int idx = start - 1 + slotOffset;
                if (idx >= 0 && idx < userOut.Length)
                    return ResolveUserOutId(userOut[idx], physicalToChannelName, chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName, outMainSrc, outP16Src);
                return "";
            }

            // Input-style block: AN1-8..AN25-32, A1-8..A41-48, B1-8..B41-48, UIN1-8..UIN25-32
            int[] phys = ResolveInputBlockToPhysical(blockName, userIn);
            int physId = phys[slotOffset];
            string mappedName;
            if (physId > 0 && physicalToChannelName.TryGetValue(physId, out mappedName))
                return mappedName;
            if (physId >= 161 && physId <= 166)
            {
                int auxIdx = physId - 161;
                return !string.IsNullOrEmpty(auxNames[auxIdx]) ? auxNames[auxIdx] : ("Aux " + (auxIdx + 1));
            }

            return "";
        }

        private static string ResolveUserOutId(
            int uoutId,
            Dictionary<int, string> physicalToChannelName,
            string[] chNames,
            string[] auxNames,
            string[] busNames,
            string[] mtxNames,
            string mainStName,
            string mainMonoName,
            int[] outMainSrc,
            int[] outP16Src)
        {
            // X32 v4 /config/userrout/out ID table:
            // 0=Off, 1..32=AN, 33..80=AES50A, 81..128=AES50B, 129..160=Card,
            // 161..166=AuxIn 1..6, 167..168=TB, 169..184=Out 1..16,
            // 185..200=P16 1..16, 201..206=AuxOut 1..6, 207..208=Mon L/R
            if (uoutId <= 0) return "";
            if (uoutId <= 166)
            {
                string mapped;
                if (physicalToChannelName.TryGetValue(uoutId, out mapped))
                    return mapped;
                if (uoutId >= 161 && uoutId <= 166)
                {
                    int auxIdx = uoutId - 161;
                    return !string.IsNullOrEmpty(auxNames[auxIdx]) ? auxNames[auxIdx] : ("Aux " + (auxIdx + 1));
                }
                return "";
            }
            if (uoutId == 167 || uoutId == 168) return "Talkback";
            if (uoutId >= 169 && uoutId <= 184)
                return ResolveOutputSourceId(outMainSrc[uoutId - 169], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (uoutId >= 185 && uoutId <= 200)
                return ResolveOutputSourceId(outP16Src[uoutId - 185], chNames, auxNames, busNames, mtxNames, mainStName, mainMonoName);
            if (uoutId >= 201 && uoutId <= 206)
                return "Aux Out " + (uoutId - 200);
            if (uoutId == 207) return "Mon L";
            if (uoutId == 208) return "Mon R";
            return "";
        }

        private static int[] ResolveAuxRemapToPhysical(string remapBlock)
        {
            // Default: AUX1-4 -> physical 161..164
            int[] result = new int[] { 161, 162, 163, 164 };
            if (string.IsNullOrEmpty(remapBlock) || remapBlock.StartsWith("AUX", StringComparison.OrdinalIgnoreCase))
                return result;

            int start = ParseBlockStart(remapBlock);
            if (start <= 0)
                return result;

            if (remapBlock.StartsWith("AN", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 4; i++)
                    result[i] = start + i;
            }
            else if (remapBlock.StartsWith("A", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 4; i++)
                    result[i] = 32 + start + i;
            }
            else if (remapBlock.StartsWith("B", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 4; i++)
                    result[i] = 80 + start + i;
            }
            else if (remapBlock.StartsWith("CARD", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 4; i++)
                    result[i] = 128 + start + i;
            }
            return result;
        }

        private static int[] ResolveInputBlockToPhysical(string blockName, int[] userIn)
        {
            int[] result = new int[8];
            if (string.IsNullOrEmpty(blockName))
                return result;

            int start = ParseBlockStart(blockName);
            if (start <= 0)
                return result;

            if (blockName.StartsWith("AN", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 8; i++)
                    result[i] = start + i; // 1..32
            }
            else if (blockName.StartsWith("UIN", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 8; i++)
                {
                    int idx = start - 1 + i;
                    if (idx >= 0 && idx < userIn.Length)
                        result[i] = userIn[idx];
                }
            }
            else if (blockName.StartsWith("A", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 8; i++)
                    result[i] = 32 + start + i; // 33..80 (AES50 A)
            }
            else if (blockName.StartsWith("B", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 8; i++)
                    result[i] = 80 + start + i; // 81..128 (AES50 B)
            }
            else if (blockName.StartsWith("CARD", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < 8; i++)
                    result[i] = 128 + start + i; // 129..160
            }
            return result;
        }

        private static string ResolveOutputSourceId(
            int srcId,
            string[] chNames,
            string[] auxNames,
            string[] busNames,
            string[] mtxNames,
            string mainStName,
            string mainMonoName)
        {
            if (srcId <= 0) return "";
            if (srcId == 1) return mainStName + " L";
            if (srcId == 2) return mainStName + " R";
            if (srcId == 3) return mainMonoName;
            if (srcId >= 4 && srcId <= 19)
            {
                int b = srcId - 4;
                return !string.IsNullOrEmpty(busNames[b]) ? busNames[b] : ("Bus " + (b + 1).ToString("D2"));
            }
            if (srcId >= 20 && srcId <= 25)
            {
                int m = srcId - 20;
                return !string.IsNullOrEmpty(mtxNames[m]) ? mtxNames[m] : ("Mtx " + (m + 1).ToString("D2"));
            }
            if (srcId >= 26 && srcId <= 57)
            {
                int ch = srcId - 26;
                return !string.IsNullOrEmpty(chNames[ch]) ? chNames[ch] : ("Ch " + (ch + 1).ToString("D2"));
            }
            if (srcId >= 58 && srcId <= 65)
            {
                int a = srcId - 58;
                return !string.IsNullOrEmpty(auxNames[a]) ? auxNames[a] : ("Aux " + (a + 1));
            }
            if (srcId >= 66 && srcId <= 73)
            {
                int fx = (srcId - 66) / 2 + 1;
                string side = ((srcId - 66) % 2 == 0) ? "L" : "R";
                return "FX" + fx + " " + side;
            }
            if (srcId == 74) return "Mon L";
            if (srcId == 75) return "Mon R";
            if (srcId == 76) return "Talkback";
            return "";
        }

        private static int ParseBlockStart(string blockName)
        {
            int i = 0;
            while (i < blockName.Length && !char.IsDigit(blockName[i]))
                i++;
            int start = i;
            while (i < blockName.Length && char.IsDigit(blockName[i]))
                i++;
            if (i <= start) return 0;
            int val;
            return int.TryParse(blockName.Substring(start, i - start), out val) ? val : 0;
        }

        private static int ParseIndex(string text, int start, int length)
        {
            if (start + length > text.Length) return 0;
            int val;
            return int.TryParse(text.Substring(start, length), out val) ? val : 0;
        }

        private static bool EndsWithLR(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string t = s.Trim();
            return t.EndsWith(" L", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" R", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith("_L", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith("_R", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith("-L", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith("-R", StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> Tokenize(string line)
        {
            var tokens = new List<string>();
            int i = 0;
            int len = line.Length;
            while (i < len)
            {
                while (i < len && char.IsWhiteSpace(line[i]))
                    i++;
                if (i >= len) break;
                if (line[i] == '"')
                {
                    i++;
                    int start = i;
                    while (i < len && line[i] != '"')
                        i++;
                    tokens.Add(line.Substring(start, i - start));
                    if (i < len && line[i] == '"')
                        i++;
                }
                else
                {
                    int start = i;
                    while (i < len && !char.IsWhiteSpace(line[i]))
                        i++;
                    tokens.Add(line.Substring(start, i - start));
                }
            }
            return tokens;
        }
    }
}
