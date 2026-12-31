using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace XLiveCore
{
    public enum SessionOutputMode
    {
        CombineHere = 0,
        CombineSubfolder = 1,
        SeparateFolders = 2
    }

    public sealed class OutputTarget
    {
        public int LeftIndex { get; set; }
        public int RightIndex { get; set; } = -1;
        public string DisplayName { get; set; }
        public string FileName { get; set; }
        public string LeftFileName { get; set; }
        public string RightFileName { get; set; }
        public bool IsStereo => RightIndex >= 0;
        public int ChannelCount => IsStereo ? 2 : 1;
    }

    public sealed class SplitSubJob
    {
        public string OutputDirectory { get; set; }
        public string SessionBaseName { get; set; }
        public string[] Files { get; set; }
        public uint TotalFrames { get; set; }
    }

    public sealed class SplitJob
    {
        public SplitSubJob[] SubJobs { get; set; }
        public OutputTarget[] Targets { get; set; }
        public uint SampleRate { get; set; }
        public int ChannelCount { get; set; }
        public bool OverwriteExisting { get; set; }
        public ProjectExportFormat ProjectExport { get; set; }
    }

    public sealed class SplitProgress
    {
        public int Bar { get; set; } // 1 = current file, 2 = overall
        public string Text { get; set; }
        public int Value { get; set; } = -1;
        public int Maximum { get; set; } = -1;
    }

    public static class WavSplitter
    {
        private sealed class ActiveWriter
        {
            public OutputTarget Target { get; set; }
            public BinaryWriter Writer { get; set; }
            public int MaxAbs { get; set; }
        }

        private static string StripLeadingChannelNumber(string name, out string prefix)
        {
            prefix = "";
            if (string.IsNullOrEmpty(name))
                return "";
            int i = 0;
            while (i < name.Length && char.IsDigit(name[i]))
                i++;
            if (i > 0 && i < name.Length && (name[i] == '-' || name[i] == '_' || name[i] == ' '))
            {
                prefix = name.Substring(0, i);
                return name.Substring(i + 1).Trim();
            }
            return name;
        }

        private static bool TryGetStereoMatchKey(string name, out bool isLeft, out string matchKey, out string channelPrefix)
        {
            isLeft = false;
            matchKey = null;
            channelPrefix = "";
            if (string.IsNullOrWhiteSpace(name))
                return false;

            string withoutPrefix = StripLeadingChannelNumber(name.Trim(), out channelPrefix);
            if (withoutPrefix.Length < 2)
                return false;

            string[] suffixesL = { " L", "_L", "-L" };
            string[] suffixesR = { " R", "_R", "-R" };
            foreach (string s in suffixesL)
            {
                if (withoutPrefix.Length > s.Length && withoutPrefix.EndsWith(s, StringComparison.OrdinalIgnoreCase))
                {
                    isLeft = true;
                    matchKey = withoutPrefix.Substring(0, withoutPrefix.Length - s.Length).Trim();
                    return matchKey.Length > 0;
                }
            }
            foreach (string s in suffixesR)
            {
                if (withoutPrefix.Length > s.Length && withoutPrefix.EndsWith(s, StringComparison.OrdinalIgnoreCase))
                {
                    isLeft = false;
                    matchKey = withoutPrefix.Substring(0, withoutPrefix.Length - s.Length).Trim();
                    return matchKey.Length > 0;
                }
            }

            char last = withoutPrefix[withoutPrefix.Length - 1];
            if (last == 'L' || last == 'R')
            {
                string stem = withoutPrefix.Substring(0, withoutPrefix.Length - 1).Trim();
                if (stem.Length > 0)
                {
                    isLeft = last == 'L';
                    matchKey = stem;
                    return true;
                }
            }
            return false;
        }

        public static OutputTarget[] BuildOutputTargets(IReadOnlyList<string> allChannelNames, IReadOnlyList<int> selectedIndices, bool combineStereoPairs)
        {
            var targets = new List<OutputTarget>(selectedIndices.Count);
            var consumed = new HashSet<int>();

            if (combineStereoPairs)
            {
                var rightByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var rightPrefixByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (int cl in selectedIndices)
                {
                    if (TryGetStereoMatchKey(allChannelNames[cl], out bool isLeft, out string matchKey, out string chPrefix) && !isLeft)
                    {
                        if (!rightByKey.ContainsKey(matchKey))
                        {
                            rightByKey[matchKey] = cl;
                            rightPrefixByKey[matchKey] = chPrefix;
                        }
                    }
                }

                foreach (int cl in selectedIndices)
                {
                    if (consumed.Contains(cl))
                        continue;
                    string rawName = allChannelNames[cl];
                    if (TryGetStereoMatchKey(rawName, out bool isLeft, out string matchKey, out string leftPrefix)
                        && isLeft
                        && rightByKey.TryGetValue(matchKey, out int rightIdx)
                        && !consumed.Contains(rightIdx))
                    {
                        consumed.Add(cl);
                        consumed.Add(rightIdx);
                        string rightPrefix = rightPrefixByKey[matchKey];
                        string combinedName = (leftPrefix.Length > 0 && rightPrefix.Length > 0)
                            ? $"{leftPrefix}-{rightPrefix}-{matchKey}"
                            : matchKey;
                        string rightRawName = allChannelNames[rightIdx];
                        targets.Add(new OutputTarget
                        {
                            LeftIndex = cl,
                            RightIndex = rightIdx,
                            DisplayName = combinedName,
                            FileName = XLiveSession.SanitizeFileName(combinedName, "Stereo_" + (cl + 1).ToString("D2")) + ".wav",
                            LeftFileName = XLiveSession.SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav",
                            RightFileName = XLiveSession.SanitizeFileName(rightRawName, (rightIdx + 1).ToString("D2") + "-") + ".wav"
                        });
                        continue;
                    }
                    consumed.Add(cl);
                    targets.Add(new OutputTarget
                    {
                        LeftIndex = cl,
                        DisplayName = rawName,
                        FileName = XLiveSession.SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav"
                    });
                }
            }
            else
            {
                foreach (int cl in selectedIndices)
                {
                    string rawName = allChannelNames[cl];
                    targets.Add(new OutputTarget
                    {
                        LeftIndex = cl,
                        DisplayName = rawName,
                        FileName = XLiveSession.SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav"
                    });
                }
            }

            return targets.ToArray();
        }

        public static Task SplitAsync(SplitJob job, IProgress<SplitProgress> progress, Action<string> log, CancellationToken cancellationToken)
        {
            return Task.Run(() => Split(job, progress, log, cancellationToken), cancellationToken);
        }

        public static void Split(SplitJob job, IProgress<SplitProgress> progress, Action<string> log, CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();

            const int fixedBufferSeconds = 2;
            int bufferFrames = Math.Max(1, fixedBufferSeconds * (int)job.SampleRate);
            int frameSize = job.ChannelCount * 4;
            const int outBufferSize = 64 * 1024;

            int totalFilesAllJobs = 0;
            foreach (SplitSubJob sj in job.SubJobs)
                totalFilesAllJobs += sj.Files.Length;

            int totalWritten = 0;
            int totalSkipped = 0;
            int tick = 0;
            progress?.Report(new SplitProgress { Bar = 2, Text = "", Value = tick++, Maximum = totalFilesAllJobs });

            byte[] block = new byte[bufferFrames * frameSize];
            byte[] intBuf = new byte[bufferFrames * 6]; // up to stereo 24-bit per frame

            foreach (SplitSubJob subJob in job.SubJobs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (job.SubJobs.Length > 1)
                    log?.Invoke($"{DateTime.Now} === Session {subJob.SessionBaseName} -> {subJob.OutputDirectory} ===");

                var writers = new List<ActiveWriter>(job.Targets.Length);
                try
                {
                    foreach (OutputTarget target in job.Targets)
                    {
                        string outPath = Path.Combine(subJob.OutputDirectory, target.FileName);
                        if (!job.OverwriteExisting && File.Exists(outPath))
                        {
                            totalSkipped++;
                            log?.Invoke($"{DateTime.Now} Skipped existing file -> {outPath}");
                            continue;
                        }
                        FileMode mode = job.OverwriteExisting ? FileMode.Create : FileMode.CreateNew;
                        if (job.OverwriteExisting)
                        {
                            DeletePeakFilesForAudio(outPath, log);
                            if (target.IsStereo)
                            {
                                if (!string.IsNullOrEmpty(target.LeftFileName))
                                    DeletePeakFilesForAudio(Path.Combine(subJob.OutputDirectory, target.LeftFileName), log);
                                if (!string.IsNullOrEmpty(target.RightFileName))
                                    DeletePeakFilesForAudio(Path.Combine(subJob.OutputDirectory, target.RightFileName), log);
                            }
                        }
                        var outStream = new FileStream(outPath, mode, FileAccess.Write, FileShare.None, outBufferSize);
                        writers.Add(new ActiveWriter
                        {
                            Target = target,
                            Writer = new BinaryWriter(outStream),
                            MaxAbs = 0
                        });
                    }

                    totalWritten += writers.Count;

                    if (writers.Count > 0)
                    {
                        foreach (ActiveWriter aw in writers)
                        {
                            ushort numChannels = (ushort)aw.Target.ChannelCount;
                            uint dataLen = subJob.TotalFrames * 3u * numChannels;
                            uint totalLen = dataLen + 36u;
                            WriteWavHeader(aw.Writer, job.SampleRate, numChannels, totalLen, dataLen);
                        }

                        foreach (string f in subJob.Files)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            progress?.Report(new SplitProgress { Bar = 2, Text = f });
                            const int fileStreamBufferSize = 256 * 1024;
                            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, fileStreamBufferSize, FileOptions.SequentialScan))
                            using (var br = new BinaryReader(fs))
                            {
                                br.ReadBytes(32760);
                                br.ReadBytes(4); // "data"
                                uint dataChunk = br.ReadUInt32();
                                uint totalFileFrames = dataChunk / (uint)frameSize;
                                log?.Invoke($"{DateTime.Now} Processing->{f}");

                                for (uint r = 0; r < totalFileFrames; r += (uint)bufferFrames)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    int toRead = (int)Math.Min(bufferFrames, totalFileFrames - r);
                                    int bytesNeeded = toRead * frameSize;
                                    int bytesRead = 0;
                                    while (bytesRead < bytesNeeded)
                                    {
                                        int n = fs.Read(block, bytesRead, bytesNeeded - bytesRead);
                                        if (n == 0) break;
                                        bytesRead += n;
                                    }
                                    int framesRead = bytesRead / frameSize;
                                    if (framesRead == 0) break;

                                    foreach (ActiveWriter aw in writers)
                                    {
                                        int maxAbs = aw.MaxAbs;
                                        if (aw.Target.IsStereo)
                                        {
                                            int leftOff = 1 + aw.Target.LeftIndex * 4;
                                            int rightOff = 1 + aw.Target.RightIndex * 4;
                                            for (int xy = 0; xy < framesRead; xy++)
                                            {
                                                int baseOff = xy * frameSize;
                                                int lo = baseOff + leftOff;
                                                int ro = baseOff + rightOff;
                                                int d = xy * 6;
                                                byte lb0 = block[lo];
                                                byte lb1 = block[lo + 1];
                                                byte lb2 = block[lo + 2];
                                                byte rb0 = block[ro];
                                                byte rb1 = block[ro + 1];
                                                byte rb2 = block[ro + 2];
                                                intBuf[d] = lb0;
                                                intBuf[d + 1] = lb1;
                                                intBuf[d + 2] = lb2;
                                                intBuf[d + 3] = rb0;
                                                intBuf[d + 4] = rb1;
                                                intBuf[d + 5] = rb2;

                                                int ls = ((sbyte)lb2 << 16) | (lb1 << 8) | lb0;
                                                int la = ls < 0 ? -ls : ls;
                                                if (la > maxAbs) maxAbs = la;
                                                int rs = ((sbyte)rb2 << 16) | (rb1 << 8) | rb0;
                                                int ra = rs < 0 ? -rs : rs;
                                                if (ra > maxAbs) maxAbs = ra;
                                            }
                                            aw.Writer.Write(intBuf, 0, framesRead * 6);
                                        }
                                        else
                                        {
                                            int srcOffset = 1 + aw.Target.LeftIndex * 4;
                                            for (int xy = 0; xy < framesRead; xy++)
                                            {
                                                int off = xy * frameSize + srcOffset;
                                                int d = xy * 3;
                                                byte b0 = block[off];
                                                byte b1 = block[off + 1];
                                                byte b2 = block[off + 2];
                                                intBuf[d] = b0;
                                                intBuf[d + 1] = b1;
                                                intBuf[d + 2] = b2;

                                                int sample = ((sbyte)b2 << 16) | (b1 << 8) | b0;
                                                int abs = sample < 0 ? -sample : sample;
                                                if (abs > maxAbs) maxAbs = abs;
                                            }
                                            aw.Writer.Write(intBuf, 0, framesRead * 3);
                                        }
                                        aw.MaxAbs = maxAbs;
                                    }

                                    progress?.Report(new SplitProgress
                                    {
                                        Bar = 1,
                                        Text = $"{r + framesRead} of {totalFileFrames}",
                                        Value = (int)(r + framesRead),
                                        Maximum = (int)totalFileFrames
                                    });
                                }

                                progress?.Report(new SplitProgress
                                {
                                    Bar = 1,
                                    Text = $"{totalFileFrames} of {totalFileFrames}",
                                    Value = (int)totalFileFrames
                                });
                            }
                            progress?.Report(new SplitProgress
                            {
                                Bar = 2,
                                Text = $"{tick} of {totalFilesAllJobs}",
                                Value = tick++
                            });
                            log?.Invoke($"{DateTime.Now} Complete->{f}");
                        }
                    }
                    else
                    {
                        foreach (string f in subJob.Files)
                        {
                            progress?.Report(new SplitProgress
                            {
                                Bar = 2,
                                Text = $"{tick} of {totalFilesAllJobs}",
                                Value = tick++
                            });
                        }
                    }
                }
                finally
                {
                    foreach (ActiveWriter aw in writers)
                        aw.Writer?.Dispose();
                }

                if (writers.Count > 0)
                {
                    log?.Invoke(job.SubJobs.Length > 1
                        ? $"--- Peak Levels ({subJob.SessionBaseName}) ---"
                        : "--- Peak Levels ---");
                    foreach (ActiveWriter aw in writers)
                    {
                        string peakText;
                        if (aw.MaxAbs == 0)
                        {
                            peakText = "-inf dBFS [SILENT]";
                        }
                        else
                        {
                            double dbfs = 20.0 * Math.Log10(aw.MaxAbs / 8388608.0);
                            string clipFlag = aw.MaxAbs >= 8388607 ? " [CLIP]" : "";
                            peakText = string.Format(CultureInfo.InvariantCulture, "{0:0.0} dBFS{1}", dbfs, clipFlag);
                        }
                        string mode = aw.Target.IsStereo ? " (stereo)" : "";
                        log?.Invoke($"  {aw.Target.DisplayName}{mode}: {peakText}");
                    }
                }

                string exportedPath = ProjectExporter.Export(job, subJob);
                if (!string.IsNullOrEmpty(exportedPath))
                    log?.Invoke($"{DateTime.Now} Created project -> {exportedPath}");
            }

            sw.Stop();
            log?.Invoke(string.Format("{0} Splitting Complete! Wrote {1} file(s), skipped {2}, elapsed {3:mm\\:ss}.", DateTime.Now, totalWritten, totalSkipped, sw.Elapsed));
        }

        public static void DeletePeakFilesForAudio(string wavPath, Action<string> log)
        {
            string dir = Path.GetDirectoryName(wavPath);
            string fileName = Path.GetFileName(wavPath);
            string noExt = Path.GetFileNameWithoutExtension(wavPath);
            string peaksDir = Path.Combine(dir, "peaks");
            string[] candidates =
            {
                wavPath + ".reapeaks",
                Path.ChangeExtension(wavPath, ".reapeaks"),
                Path.Combine(peaksDir, fileName + ".reapeaks"),
                Path.Combine(peaksDir, noExt + ".reapeaks")
            };
            foreach (string peakFile in candidates)
            {
                try
                {
                    if (File.Exists(peakFile))
                    {
                        File.Delete(peakFile);
                        log?.Invoke($"{DateTime.Now} Removed stale peak file -> {peakFile}");
                    }
                }
                catch
                {
                }
            }
        }

        public static void WriteWavHeader(BinaryWriter b, uint sampleRate, ushort numChannels, uint totalLen, uint dataLen)
        {
            const ushort bitsPerSample = 24;
            ushort blockAlign = (ushort)(numChannels * (bitsPerSample / 8));
            uint byteRate = sampleRate * blockAlign;

            byte[] riff = { 0x52, 0x49, 0x46, 0x46 }; // "RIFF"
            byte[] waveFmt = { 0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20, 0x10, 0x00, 0x00, 0x00, 0x01, 0x00 };
            byte[] dataTag = { 0x64, 0x61, 0x74, 0x61 }; // "data"

            b.Write(riff);
            b.Write(totalLen);
            b.Write(waveFmt);
            b.Write(numChannels);
            b.Write(sampleRate);
            b.Write(byteRate);
            b.Write(blockAlign);
            b.Write(bitsPerSample);
            b.Write(dataTag);
            b.Write(dataLen);
        }
    }
}
