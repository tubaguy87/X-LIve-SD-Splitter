using System.Collections.Generic;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace X_Live_SD_Splitter
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            DateTime buildTime = new DateTime(2000, 1, 1).AddDays(version.Build).AddSeconds(version.Revision * 2);
            Text = string.Format("XLive SD Splitter  v{0}.{1}.{2}-{3} ({4:yyyy-MM-dd HH:mm})", version.Major, version.Minor, version.Build, version.Revision, buildTime);
            LoadLastDirectories(out lastCardDir, out lastOutputDir);
            RefreshPresetList();
        }

        private static string GetAppDataDirectory()
        {
            string dir = Path.Combine(Application.UserAppDataPath, "XLive SD Splitter");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return dir;
        }

        private static string GetPresetDirectory()
        {
            string dir = Path.Combine(GetAppDataDirectory(), "ChannelPresets");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return dir;
        }

        private static string GetLastDirsFilePath()
        {
            return Path.Combine(GetAppDataDirectory(), "lastdirs.txt");
        }

        private static void LoadLastDirectories(out string lastCardDir, out string lastOutputDir)
        {
            lastCardDir = null;
            lastOutputDir = null;
            try
            {
                string file = GetLastDirsFilePath();
                if (!File.Exists(file)) return;
                string[] lines = File.ReadAllLines(file);
                if (lines.Length > 0 && Directory.Exists(lines[0]))
                    lastCardDir = lines[0];
                if (lines.Length > 1 && Directory.Exists(lines[1]))
                    lastOutputDir = lines[1];
            }
            catch
            {
            }
        }

        private static void SaveLastDirectories(string lastCardDir, string lastOutputDir)
        {
            try
            {
                File.WriteAllLines(GetLastDirsFilePath(), new string[]
                {
                    lastCardDir ?? "",
                    lastOutputDir ?? ""
                });
            }
            catch
            {
            }
        }

        private void RefreshPresetList()
        {
            presetCombo.Items.Clear();
            string dir = GetPresetDirectory();
            if (!Directory.Exists(dir)) return;
            foreach (string path in Directory.GetFiles(dir, "*.txt"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(name))
                    presetCombo.Items.Add(name);
            }
            if (presetCombo.Items.Count > 0)
                presetCombo.SelectedIndex = 0;
        }

        private static string SanitizeFileName(string name, string fallback = "Preset")
        {
            if (string.IsNullOrWhiteSpace(name))
                return fallback;
            string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
            return string.IsNullOrEmpty(safe) ? fallback : safe;
        }

        private void btnSavePreset_Click(object sender, EventArgs e)
        {
            if (channelList.Items.Count == 0)
            {
                MessageBox.Show("No channels in the list. Run Validate first.", "Save Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string name = Microsoft.VisualBasic.Interaction.InputBox("Enter a name for this channel preset:", "Save Preset", "My Preset", -1, -1);
            if (string.IsNullOrWhiteSpace(name))
                return;
            string safeName = SanitizeFileName(name, "Preset");
            string dir = GetPresetDirectory();
            string filePath = Path.Combine(dir, safeName + ".txt");
            var lines = new List<string>();
            for (int i = 0; i < channelList.Items.Count; i++)
            {
                if (channelList.GetItemChecked(i))
                    lines.Add(channelList.Items[i].ToString());
            }
            File.WriteAllLines(filePath, lines.ToArray());
            RefreshPresetList();
            for (int i = 0; i < presetCombo.Items.Count; i++)
            {
                if (string.Equals(presetCombo.Items[i].ToString(), safeName, StringComparison.OrdinalIgnoreCase))
                {
                    presetCombo.SelectedIndex = i;
                    break;
                }
            }
            MessageBox.Show("Preset saved.", "Save Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void btnLoadPreset_Click(object sender, EventArgs e)
        {
            if (channelList.Items.Count == 0)
            {
                MessageBox.Show("No channels in the list. Run Validate first.", "Load Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (presetCombo.SelectedItem == null)
            {
                MessageBox.Show("Select a preset from the list, or save one first.", "Load Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string filePath = GetSelectedPresetFilePath();
            if (filePath == null || !File.Exists(filePath))
            {
                MessageBox.Show("Preset file not found.", "Load Preset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string[] lines = File.ReadAllLines(filePath);
            for (int i = 0; i < channelList.Items.Count; i++)
                channelList.SetItemChecked(i, false);
            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;
                bool matched = false;
                for (int i = 0; i < channelList.Items.Count; i++)
                {
                    if (string.Equals(channelList.Items[i].ToString(), trimmed, StringComparison.Ordinal))
                    {
                        channelList.SetItemChecked(i, true);
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                {
                    int idx;
                    if (int.TryParse(trimmed, out idx) && idx >= 0 && idx < channelList.Items.Count)
                        channelList.SetItemChecked(idx, true);
                }
            }
        }

        private string GetSelectedPresetFilePath()
        {
            if (presetCombo.SelectedItem == null) return null;
            string name = presetCombo.SelectedItem.ToString();
            if (string.IsNullOrWhiteSpace(name)) return null;
            string safeName = SanitizeFileName(name, null);
            if (string.IsNullOrEmpty(safeName)) return null;
            return Path.Combine(GetPresetDirectory(), safeName + ".txt");
        }

        private void btnRenamePreset_Click(object sender, EventArgs e)
        {
            if (presetCombo.SelectedItem == null)
            {
                MessageBox.Show("Select a preset to rename.", "Rename Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string currentPath = GetSelectedPresetFilePath();
            if (currentPath == null || !File.Exists(currentPath))
            {
                MessageBox.Show("Preset file not found.", "Rename Preset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string currentName = presetCombo.SelectedItem.ToString();
            string newName = Microsoft.VisualBasic.Interaction.InputBox("Enter new name for this preset:", "Rename Preset", currentName, -1, -1);
            if (string.IsNullOrWhiteSpace(newName) || newName == currentName)
                return;
            string safeNew = SanitizeFileName(newName, "Preset");
            string newPath = Path.Combine(GetPresetDirectory(), safeNew + ".txt");
            if (File.Exists(newPath))
            {
                MessageBox.Show("A preset with that name already exists.", "Rename Preset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                File.Move(currentPath, newPath);
                RefreshPresetList();
                for (int i = 0; i < presetCombo.Items.Count; i++)
                {
                    if (string.Equals(presetCombo.Items[i].ToString(), safeNew, StringComparison.OrdinalIgnoreCase))
                    {
                        presetCombo.SelectedIndex = i;
                        break;
                    }
                }
                MessageBox.Show("Preset renamed.", "Rename Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not rename preset: " + ex.Message, "Rename Preset", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnDeletePreset_Click(object sender, EventArgs e)
        {
            if (presetCombo.SelectedItem == null)
            {
                MessageBox.Show("Select a preset to delete.", "Delete Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string path = GetSelectedPresetFilePath();
            if (path == null || !File.Exists(path))
            {
                MessageBox.Show("Preset file not found.", "Delete Preset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var result = MessageBox.Show(
                "Delete the preset \"" + presetCombo.SelectedItem.ToString() + "\"? This cannot be undone.",
                "Delete Preset",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (result != DialogResult.Yes)
                return;
            try
            {
                File.Delete(path);
                RefreshPresetList();
                MessageBox.Show("Preset deleted.", "Delete Preset", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not delete preset: " + ex.Message, "Delete Preset", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public class Bwu
        {
            public int Flag;
            public string s;
            public int i1;
            public int i2;

            public Bwu(int Flag, string s, int i1, int i2)
            {
                this.Flag = Flag;
                this.s = s;
                this.i1 = i1;
                this.i2 = i2;
            }
        }

        private sealed class ChannelTarget
        {
            public int Index { get; set; }
            public string FileName { get; set; }
        }

        private sealed class SplitJob
        {
            public string OutputDirectory { get; set; }
            public string[] Files { get; set; }
            public ChannelTarget[] Channels { get; set; }
            public int BufferSeconds { get; set; }
            public uint SampleRate { get; set; }
            public int ChannelCount { get; set; }
            public uint TotalFrames { get; set; }
            public bool OverwriteExisting { get; set; }
        }

        BackgroundWorker bw;
        private progressForm pf = new progressForm();
        private delegate void ObjectDelegate(object obj);
        private string lastCardDir;
        private string lastOutputDir;
        public static string Hexify(int x)
        {
            return x >= 0 ? x.ToString("X2") : "";
        }

        uint totalFrames = 0;
        uint bitRate1 = 0;
        int channels1 = 0;
        bool isValidated = false;
        private void btnAddCard_Click(object sender, EventArgs e)
        {
            isValidated = false;
            if (!string.IsNullOrEmpty(lastCardDir) && Directory.Exists(lastCardDir))
                sdCardOpener.InitialDirectory = lastCardDir;
            if (sdCardOpener.ShowDialog() != DialogResult.OK)
                return;
            if (AddCardFromFile(sdCardOpener.FileName))
            {
                lastCardDir = Path.GetDirectoryName(sdCardOpener.FileName);
                SaveLastDirectories(lastCardDir, lastOutputDir);
            }
            else
            {
                MessageBox.Show("Could not read session header from:\n" + sdCardOpener.FileName, "Add Card", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnRemoveCard_Click(object sender, EventArgs e)
        {
            RemoveSelectedCards();
        }

        private void gridSdCards_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && gridSdCards.Enabled)
            {
                RemoveSelectedCards();
                e.Handled = true;
            }
        }

        private void RemoveSelectedCards()
        {
            if (gridSdCards.SelectedRows.Count == 0)
            {
                if (gridSdCards.CurrentRow != null)
                    gridSdCards.Rows.Remove(gridSdCards.CurrentRow);
            }
            else
            {
                var toRemove = new List<DataGridViewRow>();
                foreach (DataGridViewRow row in gridSdCards.SelectedRows)
                    toRemove.Add(row);
                foreach (DataGridViewRow row in toRemove)
                    gridSdCards.Rows.Remove(row);
            }
            for (int i = 0; i < gridSdCards.Rows.Count; i++)
                gridSdCards.Rows[i].Cells[0].Value = "SD" + i;
            isValidated = false;
        }

        private static string FormatSessionTimestamp(uint fatDateTime)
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
                return new DateTime(year, month, day, hour, minute, second).ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch
            {
                return fatDateTime.ToString("X8");
            }
        }

        /// <summary>
        /// Reads session header from a card file and adds one row to gridSdCards. Sets channels1 and bitRate1.
        /// Returns true if the row was added, false if the file could not be read.
        /// </summary>
        private bool AddCardFromFile(string filePath)
        {
            if (!File.Exists(filePath))
                return false;
            try
            {
                using (BinaryReader br = new BinaryReader(File.OpenRead(filePath)))
                {
                    uint s1 = br.ReadUInt32(); // session (FAT/DOS date-time)
                    uint s2 = br.ReadUInt32(); // channels
                    uint s3 = br.ReadUInt32(); // sample rate
                    if (s2 == 0 || s3 == 0)
                        return false;
                    uint s4 = br.ReadUInt32(); // session again
                    uint s5 = br.ReadUInt32(); // files
                    uint s6 = br.ReadUInt32(); // something
                    uint s7 = br.ReadUInt32(); // total frames
                    uint s8 = br.ReadUInt32(); // bytes per channel in file 1
                    channels1 = (int)s2;
                    bitRate1 = s3;
                    gridSdCards.Rows.Add("SD" + gridSdCards.RowCount, FormatSessionTimestamp(s1), (int)s2, (int)s3, (int)s5, (float)s7 / s3, Path.GetDirectoryName(filePath), s7);
                }
                isValidated = false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void gridSdCards_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void gridSdCards_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;
            string[] paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            int added = 0;
            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                string targetFile = null;
                if (File.Exists(path) && string.Equals(Path.GetExtension(path), ".bin", StringComparison.OrdinalIgnoreCase))
                {
                    targetFile = path;
                }
                else if (Directory.Exists(path))
                {
                    string candidate = Path.Combine(path, "SE_LOG.BIN");
                    if (File.Exists(candidate))
                        targetFile = candidate;
                }
                if (targetFile != null && AddCardFromFile(targetFile))
                {
                    added++;
                    lastCardDir = Path.GetDirectoryName(targetFile);
                }
            }
            if (added > 0)
                SaveLastDirectories(lastCardDir, lastOutputDir);
            if (added > 0 && added < paths.Length)
                MessageBox.Show(string.Format("Added {0} card(s). Some items were skipped (not .bin or missing SE_LOG.BIN).", added), "Drag and drop", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }


        private void btnValidate_Click(object sender, EventArgs e)
        {
            channelList.Items.Clear();
            fileList.Items.Clear();
            totalFrames = 0;
            if (gridSdCards.Rows.Count < 1)
            {
                MessageBox.Show("Add Card(s) First");
                return;
            }

            int expectedChannels = (int)gridSdCards.Rows[0].Cells[2].Value;
            int expectedSampleRate = (int)gridSdCards.Rows[0].Cells[3].Value;
            if (expectedChannels <= 0 || expectedSampleRate <= 0)
            {
                MessageBox.Show("First card has invalid channel count or sample rate.", "Validate", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            channels1 = expectedChannels;
            bitRate1 = (uint)expectedSampleRate;

            for (int x = 1; x <= expectedChannels; x++)
            {
                channelList.Items.Add("Channel " + x.ToString("D2"), true);
            }

            foreach (DataGridViewRow dr in gridSdCards.Rows)
            {
                if (dr.Cells[1].Value == null)
                    continue;
                int cardChannels = (int)dr.Cells[2].Value;
                int cardSampleRate = (int)dr.Cells[3].Value;
                if (cardChannels != expectedChannels || cardSampleRate != expectedSampleRate)
                {
                    MessageBox.Show(
                        string.Format("Card mismatch: expected {0} ch @ {1} Hz, found {2} ch @ {3} Hz.", expectedChannels, expectedSampleRate, cardChannels, cardSampleRate),
                        "Validate",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                totalFrames += (uint)dr.Cells[7].Value;
                string dp = (string)dr.Cells[6].Value;
                for (int x = 1; x <= (int)dr.Cells[4].Value; x++)
                {
                    string fName = Path.Combine(dp, "000000" + Hexify(x) + ".WAV");
                    if (File.Exists(fName))
                    {
                        fileList.Items.Add(fName);
                    }
                    else
                        MessageBox.Show("File " + fName + " is invalid");
                }
            }
            TimeSpan t = TimeSpan.FromSeconds((double)totalFrames / bitRate1);

            string answer = string.Format("{0:D2}h:{1:D2}m:{2:D2}s:{3:D3}ms",
                            (int)t.TotalHours,
                            t.Minutes,
                            t.Seconds,
                            t.Milliseconds);
            summaryTextBox.Text = "Total Frames: " + totalFrames + " Total Time: " + answer;
            isValidated = true;
        }

        private void btnProcess_Click(object sender, EventArgs ef)
        {
            if (!isValidated)
            {
                MessageBox.Show("Validate First Please");
                return;
            }
            if (channelList.CheckedItems.Count < 1)
            {
                MessageBox.Show("No Channels Selected");
                return;
            }
            if (fileList.Items.Count < 1)
            {
                MessageBox.Show("No WAV files found to process.");
                return;
            }
            if ((ulong)totalFrames * 3UL + 36UL > uint.MaxValue)
            {
                MessageBox.Show("Total output size per channel exceeds the 4 GB standard WAV limit.", "Output Too Large", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (!string.IsNullOrEmpty(lastOutputDir) && Directory.Exists(lastOutputDir))
                outputFolderOpener.SelectedPath = lastOutputDir;
            if (outputFolderOpener.ShowDialog() != DialogResult.OK)
                return;
            string p = outputFolderOpener.SelectedPath;
            lastOutputDir = p;
            SaveLastDirectories(lastCardDir, lastOutputDir);

            var selectedChannels = new List<ChannelTarget>(channelList.CheckedIndices.Count);
            int existingCount = 0;
            foreach (int cl in channelList.CheckedIndices)
            {
                string rawName = channelList.Items[cl].ToString();
                string fileName = SanitizeFileName(rawName, "Channel " + (cl + 1).ToString("D2")) + ".wav";
                if (File.Exists(Path.Combine(p, fileName)))
                    existingCount++;
                selectedChannels.Add(new ChannelTarget
                {
                    Index = cl,
                    FileName = fileName
                });
            }

            bool overwriteExisting = false;
            if (existingCount > 0)
            {
                var choice = MessageBox.Show(
                    string.Format("{0} output file(s) already exist in:\n{1}\n\nYes: Overwrite existing files\nNo: Skip existing files\nCancel: Abort", existingCount, p),
                    "Existing Files Found",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (choice == DialogResult.Cancel)
                    return;
                overwriteExisting = (choice == DialogResult.Yes);
            }

            ObjectDelegate del = new ObjectDelegate(writeLog);
            del.Invoke(DateTime.Now + " Saving to " + p);

            var files = new string[fileList.Items.Count];
            for (int i = 0; i < fileList.Items.Count; i++)
                files[i] = fileList.Items[i].ToString();

            var job = new SplitJob
            {
                OutputDirectory = p,
                Files = files,
                Channels = selectedChannels.ToArray(),
                BufferSeconds = (int)bufferSeconds.Value,
                SampleRate = bitRate1,
                ChannelCount = channels1,
                TotalFrames = totalFrames,
                OverwriteExisting = overwriteExisting
            };

            bw = new BackgroundWorker();
            bw.WorkerReportsProgress = true;
            bw.WorkerSupportsCancellation = true;
            bw.RunWorkerCompleted += Bw_RunWorkerCompleted;
            bw.ProgressChanged += Bw_Update1;
            bw.DoWork += (obj, e) => DoIt(obj, e, job, del);

            btnAddCard.Enabled = false;
            btnRemoveCard.Enabled = false;
            btnValidate.Enabled = false;
            btnProcess.Enabled = false;
            btnCheckAllChannels.Enabled = false;
            btnClearAllChannels.Enabled = false;
            gridSdCards.Enabled = false;
            if (pf.IsDisposed)
                pf = new progressForm();
            pf.CancelRequested -= Pf_CancelRequested;
            pf.CancelRequested += Pf_CancelRequested;
            pf.ResetForRun();
            pf.Show();
            bw.RunWorkerAsync();
        }

        private void Pf_CancelRequested(object sender, EventArgs e)
        {
            if (bw != null && bw.IsBusy)
                bw.CancelAsync();
        }


        private void Bw_Update1(object sender, ProgressChangedEventArgs s)
        {
            Bwu z = s.UserState as Bwu;
            if (z != null)
                Bw_Update(z.Flag, z.s, z.i1, z.i2);
        }

        private void Bw_Update(int Flag, string s, int i1 = -1, int i2 = -1)
        {
            if (Flag == 1)
            {
                if (i2 >= 0)
                {
                    pf.SetBar1(i1, i2);
                }
                else
                {
                    if (i1 >= 0)
                        pf.SetBar1(i1);
                }
                if (s.Length > 0)
                    pf.SetText1(s);
            }
            if (Flag == 2)
            {
                if (i2 >= 0)
                {
                    pf.SetBar2(i1, i2);
                }
                else
                {
                    if (i1 >= 0)
                        pf.SetBar2(i1);
                }
                if (s.Length > 0)
                    pf.SetText2(s);
            }
        }

        private void Bw_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            DoIt_Done();
            if (e.Cancelled)
            {
                writeLog(DateTime.Now + " Splitting cancelled.");
            }
            else if (e.Error != null)
            {
                writeLog(DateTime.Now + " Error: " + e.Error.Message);
                MessageBox.Show("An error occurred while splitting:\n" + e.Error.Message, "Split Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void DoIt(object sender, DoWorkEventArgs e, SplitJob job, ObjectDelegate del)
        {
            BackgroundWorker worker = (BackgroundWorker)sender;
            var sw = Stopwatch.StartNew();

            uint dataLen = job.TotalFrames * 3; // 24-bit mono PCM
            uint totalLen = dataLen + 36;       // RIFF chunk size = file size - 8
            int bufferFrames = Math.Max(1, job.BufferSeconds * (int)job.SampleRate);
            int frameSize = job.ChannelCount * 4;

            var writers = new List<KeyValuePair<int, BinaryWriter>>(job.Channels.Length);
            const int outBufferSize = 64 * 1024;
            int skippedCount = 0;

            try
            {
                foreach (ChannelTarget ch in job.Channels)
                {
                    string outPath = Path.Combine(job.OutputDirectory, ch.FileName);
                    if (!job.OverwriteExisting && File.Exists(outPath))
                    {
                        skippedCount++;
                        del.Invoke(DateTime.Now + " Skipped existing file -> " + outPath);
                        continue;
                    }
                    FileMode mode = job.OverwriteExisting ? FileMode.Create : FileMode.CreateNew;
                    var outStream = new FileStream(outPath, mode, FileAccess.Write, FileShare.None, outBufferSize);
                    writers.Add(new KeyValuePair<int, BinaryWriter>(ch.Index, new BinaryWriter(outStream)));
                }

                if (writers.Count > 0)
                {
                    foreach (var pair in writers)
                    {
                        Write_Wav_Header(pair.Value, job.SampleRate, totalLen, dataLen);
                    }

                    byte[] block = new byte[bufferFrames * frameSize];
                    byte[] intBuf = new byte[bufferFrames * 3]; // 24-bit per sample

                    int tick = 0;
                    worker.ReportProgress(0, new Bwu(2, "", tick++, job.Files.Length));
                    foreach (string f in job.Files)
                    {
                        if (worker.CancellationPending)
                        {
                            e.Cancel = true;
                            return;
                        }
                        worker.ReportProgress(0, new Bwu(2, f, -1, -1));
                        const int fileStreamBufferSize = 256 * 1024;
                        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, fileStreamBufferSize, FileOptions.SequentialScan))
                        using (BinaryReader br = new BinaryReader(fs))
                        {
                            br.ReadBytes(32760);
                            string head = new string(br.ReadChars(4));
                            uint dataChunk = br.ReadUInt32(); // read the data chunk size
                            uint totalFileFrames = dataChunk / (uint)frameSize;
                            del.Invoke(DateTime.Now + " Processing->" + f);

                            for (uint r = 0; r < totalFileFrames; r += (uint)bufferFrames)
                            {
                                if (worker.CancellationPending)
                                {
                                    e.Cancel = true;
                                    return;
                                }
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

                                foreach (var pair in writers)
                                {
                                    int srcOffset = 1 + pair.Key * 4; // skip low byte, take 3 bytes per channel
                                    for (int xy = 0; xy < framesRead; xy++)
                                    {
                                        int off = xy * frameSize + srcOffset;
                                        intBuf[xy * 3] = block[off];
                                        intBuf[xy * 3 + 1] = block[off + 1];
                                        intBuf[xy * 3 + 2] = block[off + 2];
                                    }
                                    pair.Value.Write(intBuf, 0, framesRead * 3);
                                }

                                worker.ReportProgress(0, new Bwu(1, (r + framesRead) + " of " + totalFileFrames, (int)(r + framesRead), (int)totalFileFrames));
                            }

                            worker.ReportProgress(0, new Bwu(1, totalFileFrames + " of " + totalFileFrames, (int)totalFileFrames, -1));
                        }
                        worker.ReportProgress(0, new Bwu(2, tick + " of " + job.Files.Length, tick++, -1));
                        del.Invoke(DateTime.Now + " Complete->" + f);
                    }
                }
            }
            finally
            {
                foreach (var pair in writers)
                {
                    if (pair.Value != null)
                        pair.Value.Dispose();
                }
            }
            sw.Stop();
            del.Invoke(string.Format("{0} Splitting Complete! Wrote {1} channel(s), skipped {2}, elapsed {3:mm\\:ss}.", DateTime.Now, writers.Count, skippedCount, sw.Elapsed));
        }

        private void Write_Wav_Header(BinaryWriter b, uint sampleRate, uint totalLen, uint dataLen)
        {
            const ushort numChannels = 1;
            const ushort bitsPerSample = 24;
            const ushort blockAlign = numChannels * (bitsPerSample / 8);
            uint byteRate = sampleRate * blockAlign;

            byte[] riff = new byte[] { 0x52, 0x49, 0x46, 0x46 }; // "RIFF"
            byte[] waveFmt = new byte[] { 0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20, 0x10, 0x00, 0x00, 0x00, 0x01, 0x00 }; // "WAVEfmt " + size(16) + PCM(1)
            byte[] dataTag = new byte[] { 0x64, 0x61, 0x74, 0x61 }; // "data"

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

        private void gridSdCards_RowsAdded(object sender, DataGridViewRowsAddedEventArgs e)
        {
            isValidated = false;
        }

        private void gridSdCards_RowsRemoved(object sender, DataGridViewRowsRemovedEventArgs e)
        {
            isValidated = false;
        }

        private void writeLog(object obj)
        {
            if (InvokeRequired)
            {

                // we then create the delegate again
                // if you've made it global then you won't need to do this
                ObjectDelegate method = new ObjectDelegate(writeLog);
                // we then simply invoke it and return
                Invoke(method, obj);
                return;
            }
            // ok so now we're here, this means we're able to update the control
            // so we unbox the object into a string
            string text = (string)obj;
            logBox.AppendText( text + "\r\n");
            //logBox.p
        }

        private void btnCheckAllChannels_Click(object sender, EventArgs e)
        {

            for (int i = 0; i < channelList.Items.Count; i++)
            {
                channelList.SetItemChecked(i, true);
            }
        }

        private void btnClearAllChannels_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < channelList.Items.Count; i++)
            {
                channelList.SetItemChecked(i, false);
            }

        }

        private void channelList_DoubleClick(object sender, EventArgs e)
        {
            CheckedListBox se = (CheckedListBox)sender;
            {
                if (se.SelectedIndex < 0)
                    return;
                int chNum = se.SelectedIndex + 1;
                string s = Microsoft.VisualBasic.Interaction.InputBox("Enter new name for channel " + chNum.ToString("D2"), "Name Channel " + chNum.ToString("D2"), se.Text, -1, -1);
                if (s.Length > 0)
                {
                    channelList.Items[se.SelectedIndex] = s;
                }
                channelList.SetItemChecked(se.SelectedIndex, true);
            }
        }

        private void DoIt_Done()
        {
            btnAddCard.Enabled = true;
            btnRemoveCard.Enabled = true;
            btnValidate.Enabled = true;
            btnProcess.Enabled = true;
            btnCheckAllChannels.Enabled = true;
            btnClearAllChannels.Enabled = true;
            gridSdCards.Enabled = true;
            if (pf != null && !pf.IsDisposed)
            {
                pf.CancelRequested -= Pf_CancelRequested;
                pf.Close();
            }
        }
    }
}