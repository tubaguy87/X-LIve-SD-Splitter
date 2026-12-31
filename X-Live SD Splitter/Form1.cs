using System.Collections.Generic;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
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
            LoadLastDirectories(out lastCardDir, out lastOutputDir, out lastSceneDir);
            cmbProjectExport.SelectedIndex = 1; // Default: Reaper (.rpp)
            cmbSessionMode.SelectedIndex = 1;   // Default: Combine (subfolder)
            RefreshPresetList();
            EnableDropRecursive(this);
        }

        private void EnableDropRecursive(Control root)
        {
            if (root == null) return;
            if (root != gridSdCards)
            {
                root.AllowDrop = true;
                root.DragEnter += gridSdCards_DragEnter;
                root.DragDrop += gridSdCards_DragDrop;
            }
            foreach (Control child in root.Controls)
            {
                EnableDropRecursive(child);
            }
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

        private static void LoadLastDirectories(out string lastCardDir, out string lastOutputDir, out string lastSceneDir)
        {
            lastCardDir = null;
            lastOutputDir = null;
            lastSceneDir = null;
            try
            {
                string file = GetLastDirsFilePath();
                if (!File.Exists(file)) return;
                string[] lines = File.ReadAllLines(file);
                if (lines.Length > 0 && Directory.Exists(lines[0]))
                    lastCardDir = lines[0];
                if (lines.Length > 1 && Directory.Exists(lines[1]))
                    lastOutputDir = lines[1];
                if (lines.Length > 2 && Directory.Exists(lines[2]))
                    lastSceneDir = lines[2];
            }
            catch
            {
            }
        }

        private static void SaveLastDirectories(string lastCardDir, string lastOutputDir, string lastSceneDir)
        {
            try
            {
                File.WriteAllLines(GetLastDirsFilePath(), new string[]
                {
                    lastCardDir ?? "",
                    lastOutputDir ?? "",
                    lastSceneDir ?? ""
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
            string defaultName = !string.IsNullOrWhiteSpace(lastImportedSceneName) ? lastImportedSceneName : "My Preset";
            string name = PromptTextAtEnd("Enter a name for this channel preset:", "Save Preset", defaultName);
            if (string.IsNullOrWhiteSpace(name))
                return;
            string safeName = SanitizeFileName(name, "Preset");
            string dir = GetPresetDirectory();
            string filePath = Path.Combine(dir, safeName + ".txt");
            var lines = new List<string>(channelList.Items.Count);
            for (int i = 0; i < channelList.Items.Count; i++)
            {
                string isChecked = channelList.GetItemChecked(i) ? "1" : "0";
                string chName = (channelList.Items[i].ToString() ?? "").Replace('\t', ' ');
                lines.Add(string.Format("{0}\t{1}\t{2}", i, isChecked, chName));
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
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                // New format: <index>\t<1|0>\t<channelName>
                string[] parts = line.Split(new char[] { '\t' }, 3);
                int idx;
                if (parts.Length == 3 && int.TryParse(parts[0], out idx) && (parts[1] == "0" || parts[1] == "1"))
                {
                    if (idx >= 0 && idx < channelList.Items.Count)
                    {
                        if (!string.IsNullOrEmpty(parts[2]))
                            channelList.Items[idx] = parts[2];
                        channelList.SetItemChecked(idx, parts[1] == "1");
                    }
                    continue;
                }

                // Legacy format fallback: checked channel name or numeric index per line
                string trimmed = line.Trim();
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

        private sealed class OutputTarget
        {
            public int LeftIndex { get; set; }
            public int RightIndex { get; set; }
            public string DisplayName { get; set; }
            public string FileName { get; set; }
            public string LeftFileName { get; set; }
            public string RightFileName { get; set; }
            public bool IsStereo { get { return RightIndex >= 0; } }
            public int ChannelCount { get { return IsStereo ? 2 : 1; } }

            public OutputTarget()
            {
                RightIndex = -1;
            }
        }

        private enum ProjectExportFormat
        {
            None = 0,
            ReaperRpp = 1,
            Fcpxml = 2,
            Ardour = 3
        }

        private enum SessionOutputMode
        {
            CombineHere = 0,
            CombineSubfolder = 1,
            SeparateFolders = 2
        }

        private sealed class SplitSubJob
        {
            public string OutputDirectory { get; set; }
            public string SessionBaseName { get; set; }
            public string[] Files { get; set; }
            public uint TotalFrames { get; set; }
        }

        private sealed class SplitJob
        {
            public SplitSubJob[] SubJobs { get; set; }
            public OutputTarget[] Targets { get; set; }
            public uint SampleRate { get; set; }
            public int ChannelCount { get; set; }
            public bool OverwriteExisting { get; set; }
            public ProjectExportFormat ProjectExport { get; set; }
        }

        BackgroundWorker bw;
        private progressForm pf = new progressForm();
        private delegate void ObjectDelegate(object obj);
        private string lastCardDir;
        private string lastOutputDir;
        private string lastSceneDir;
        private string pendingScenePath;
        private string lastImportedSceneName;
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
                SaveLastDirectories(lastCardDir, lastOutputDir, lastSceneDir);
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

        private static bool TryDecodeFatDateTime(uint fatDateTime, out DateTime result)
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

        private static string FormatSessionTimestamp(uint fatDateTime)
        {
            DateTime dt;
            if (TryDecodeFatDateTime(fatDateTime, out dt))
                return dt.ToString("yyyy-MM-dd HH:mm:ss");
            return fatDateTime.ToString("X8");
        }

        private string GetSessionBaseName()
        {
            if (gridSdCards.Rows.Count > 0 && gridSdCards.Rows[0].Cells[1].Tag is uint)
            {
                DateTime dt;
                if (TryDecodeFatDateTime((uint)gridSdCards.Rows[0].Cells[1].Tag, out dt))
                    return dt.ToString("yyyy-MM-dd_HHmmss");
            }
            return "XLive_Session";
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
                    uint s6 = br.ReadUInt32(); // marker / metadata field
                    uint s7 = br.ReadUInt32(); // total frames
                    uint s8 = br.ReadUInt32(); // bytes per channel in file 1
                    channels1 = (int)s2;
                    bitRate1 = s3;
                    int rowIdx = gridSdCards.Rows.Add("SD" + gridSdCards.RowCount, FormatSessionTimestamp(s1), (int)s2, (int)s3, (int)s5, (float)s7 / s3, Path.GetDirectoryName(filePath), s7);
                    gridSdCards.Rows[rowIdx].Cells[1].Tag = s1;
                    gridSdCards.Rows[rowIdx].Cells[4].Tag = s6;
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
            if (gridSdCards.Enabled && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void gridSdCards_DragDrop(object sender, DragEventArgs e)
        {
            if (!gridSdCards.Enabled || !e.Data.GetDataPresent(DataFormats.FileDrop))
                return;
            string[] paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            var existingDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataGridViewRow row in gridSdCards.Rows)
            {
                if (row.Cells[6].Value is string)
                    existingDirs.Add((string)row.Cells[6].Value);
            }

            var toAdd = new List<string>();
            string droppedScene = null;
            string droppedSceneFolder = null;
            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (File.Exists(path))
                {
                    string ext = Path.GetExtension(path);
                    if (string.Equals(ext, ".bin", StringComparison.OrdinalIgnoreCase))
                    {
                        toAdd.Add(path);
                    }
                    else if (string.Equals(ext, ".scn", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(ext, ".bak", StringComparison.OrdinalIgnoreCase))
                    {
                        droppedScene = path;
                    }
                }
                else if (Directory.Exists(path))
                {
                    string direct = Path.Combine(path, "SE_LOG.BIN");
                    if (File.Exists(direct))
                    {
                        toAdd.Add(direct);
                    }
                    else
                    {
                        string xliveDir = Path.Combine(path, "X_LIVE");
                        string searchRoot = Directory.Exists(xliveDir) ? xliveDir : path;
                        bool foundAnyBin = false;
                        try
                        {
                            string[] found = Directory.GetFiles(searchRoot, "SE_LOG.BIN", SearchOption.AllDirectories);
                            if (found.Length > 0)
                            {
                                Array.Sort(found, StringComparer.OrdinalIgnoreCase);
                                toAdd.AddRange(found);
                                foundAnyBin = true;
                            }
                        }
                        catch
                        {
                        }
                        if (!foundAnyBin)
                        {
                            var scenes = X32SceneParser.ScanFolder(path);
                            if (scenes.Count > 0)
                                droppedSceneFolder = path;
                        }
                    }
                }
            }

            int added = 0;
            foreach (string file in toAdd)
            {
                string dir = Path.GetDirectoryName(file);
                if (existingDirs.Contains(dir))
                    continue;
                if (AddCardFromFile(file))
                {
                    existingDirs.Add(dir);
                    added++;
                    lastCardDir = dir;
                }
            }

            if (added > 0)
            {
                SortCardsByTimestamp();
                SaveLastDirectories(lastCardDir, lastOutputDir, lastSceneDir);
            }

            if (droppedScene != null)
            {
                if (channelList.Items.Count > 0)
                {
                    ApplyX32Scene(droppedScene);
                }
                else
                {
                    pendingScenePath = droppedScene;
                    writeLog(DateTime.Now + " Queued X32 scene (will apply after Validate): " + Path.GetFileName(droppedScene));
                }
            }
            else if (droppedSceneFolder != null)
            {
                ImportX32FromFolder(droppedSceneFolder);
            }
            else if (added == 0 && paths.Length > 0)
            {
                MessageBox.Show("No new valid session files (.bin / SE_LOG.BIN) or X32 scenes (.scn / .bak) were found.", "Drag and drop", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }


        private void SortCardsByTimestamp()
        {
            if (gridSdCards.Rows.Count <= 1)
                return;
            var rows = new List<DataGridViewRow>();
            foreach (DataGridViewRow row in gridSdCards.Rows)
                rows.Add(row);
            rows.Sort((a, b) =>
            {
                uint ta = a.Cells[1].Tag is uint ? (uint)a.Cells[1].Tag : 0u;
                uint tb = b.Cells[1].Tag is uint ? (uint)b.Cells[1].Tag : 0u;
                return ta.CompareTo(tb);
            });
            gridSdCards.Rows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Cells[0].Value = "SD" + i;
                gridSdCards.Rows.Add(rows[i]);
            }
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

            SortCardsByTimestamp();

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
                channelList.Items.Add(x.ToString("D2") + "-", true);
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
                if (dr.Cells[4].Tag is uint && (uint)dr.Cells[4].Tag != 0)
                {
                    writeLog(string.Format("{0} Note: {1} has non-zero header field s6={2} (possible markers/metadata).", DateTime.Now, dr.Cells[0].Value, (uint)dr.Cells[4].Tag));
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
            if (!string.IsNullOrEmpty(pendingScenePath) && File.Exists(pendingScenePath))
            {
                string sceneToApply = pendingScenePath;
                pendingScenePath = null;
                ApplyX32Scene(sceneToApply);
            }
        }

        private void btnImportX32_Click(object sender, EventArgs e)
        {
            if (channelList.Items.Count == 0)
            {
                MessageBox.Show("No channels in the list. Run Validate first.", "Import X32 Scene", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select an X32/M32 backup folder (or Show_Scenes_Snippets folder)";
                if (!string.IsNullOrEmpty(lastSceneDir) && Directory.Exists(lastSceneDir))
                    dlg.SelectedPath = lastSceneDir;
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                ImportX32FromFolder(dlg.SelectedPath);
            }
        }

        private void ImportX32FromFolder(string folderPath)
        {
            List<X32SceneSummary> scenes = X32SceneParser.ScanFolder(folderPath);
            if (scenes.Count == 0)
            {
                MessageBox.Show("No X32 scene (.scn) or console.bak files were found in:\n" + folderPath, "Import X32 Scene", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            lastSceneDir = folderPath;
            SaveLastDirectories(lastCardDir, lastOutputDir, lastSceneDir);

            string chosenFile;
            if (scenes.Count == 1)
            {
                chosenFile = scenes[0].FilePath;
            }
            else
            {
                chosenFile = ShowX32ScenePicker(scenes);
                if (string.IsNullOrEmpty(chosenFile))
                    return;
            }

            if (channelList.Items.Count > 0)
            {
                ApplyX32Scene(chosenFile);
            }
            else
            {
                pendingScenePath = chosenFile;
                writeLog(DateTime.Now + " Queued X32 scene (will apply after Validate): " + Path.GetFileName(chosenFile));
            }
        }

        private string ShowX32ScenePicker(List<X32SceneSummary> scenes)
        {
            using (var form = new Form())
            using (var lblFilter = new Label())
            using (var txtFilter = new TextBox())
            using (var listView = new ListView())
            using (var btnOk = new Button())
            using (var btnCancel = new Button())
            {
                form.Text = string.Format("Select X32 Scene ({0} found)", scenes.Count);
                form.StartPosition = FormStartPosition.CenterParent;
                form.ClientSize = new System.Drawing.Size(680, 420);
                form.MinimumSize = new System.Drawing.Size(480, 300);

                lblFilter.AutoSize = true;
                lblFilter.Location = new System.Drawing.Point(12, 14);
                lblFilter.Text = "Filter:";

                txtFilter.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                txtFilter.Location = new System.Drawing.Point(54, 11);
                txtFilter.Size = new System.Drawing.Size(614, 20);

                listView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                listView.Location = new System.Drawing.Point(12, 39);
                listView.Size = new System.Drawing.Size(656, 332);
                listView.View = View.Details;
                listView.FullRowSelect = true;
                listView.MultiSelect = false;
                listView.HideSelection = false;
                listView.GridLines = true;
                listView.Columns.Add("Scene Name", 190);
                listView.Columns.Add("Notes", 160);
                listView.Columns.Add("Backup Folder", 185);
                listView.Columns.Add("File", 110);

                btnOk.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                btnOk.Text = "Import";
                btnOk.DialogResult = DialogResult.OK;
                btnOk.Location = new System.Drawing.Point(512, 382);
                btnOk.Size = new System.Drawing.Size(75, 25);

                btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Location = new System.Drawing.Point(593, 382);
                btnCancel.Size = new System.Drawing.Size(75, 25);

                Action populate = () =>
                {
                    string q = (txtFilter.Text ?? "").Trim();
                    listView.BeginUpdate();
                    listView.Items.Clear();
                    foreach (X32SceneSummary s in scenes)
                    {
                        if (q.Length > 0
                            && s.SceneName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && s.Notes.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && s.FolderLabel.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                            && s.FileName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }
                        var item = new ListViewItem(s.SceneName);
                        item.SubItems.Add(s.Notes);
                        item.SubItems.Add(s.FolderLabel);
                        item.SubItems.Add(s.FileName);
                        item.Tag = s.FilePath;
                        listView.Items.Add(item);
                    }
                    if (listView.Items.Count > 0)
                        listView.Items[0].Selected = true;
                    listView.EndUpdate();
                };

                txtFilter.TextChanged += (s, ev) => populate();
                listView.DoubleClick += (s, ev) =>
                {
                    if (listView.SelectedItems.Count > 0)
                    {
                        form.DialogResult = DialogResult.OK;
                        form.Close();
                    }
                };

                form.AcceptButton = btnOk;
                form.CancelButton = btnCancel;
                form.Controls.AddRange(new Control[] { lblFilter, txtFilter, listView, btnOk, btnCancel });
                populate();

                if (form.ShowDialog(this) == DialogResult.OK && listView.SelectedItems.Count > 0)
                    return listView.SelectedItems[0].Tag as string;
                return null;
            }
        }

        private void ApplyX32Scene(string filePath)
        {
            try
            {
                X32SceneResult res = X32SceneParser.Parse(filePath);
                if (!string.IsNullOrWhiteSpace(res.SceneName))
                    lastImportedSceneName = res.SceneName;
                int count = Math.Min(channelList.Items.Count, res.CardChannelNames.Length);
                for (int i = 0; i < count; i++)
                {
                    channelList.Items[i] = res.CardChannelNames[i];
                }
                writeLog(string.Format("{0} Imported X32 scene \"{1}\" ({2} named channels, CARD: {3})", DateTime.Now, res.SceneName, res.NamedChannelCount, res.CardRoutingSummary));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not parse X32 scene:\n" + ex.Message, "Import X32 Scene", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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

            string[] suffixesL = new string[] { " L", "_L", "-L" };
            string[] suffixesR = new string[] { " R", "_R", "-R" };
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

            // Also allow undelimited trailing uppercase L/R (e.g. "31-MainL" / "32-MainR")
            char last = withoutPrefix[withoutPrefix.Length - 1];
            if (last == 'L' || last == 'R')
            {
                string stem = withoutPrefix.Substring(0, withoutPrefix.Length - 1).Trim();
                if (stem.Length > 0)
                {
                    isLeft = (last == 'L');
                    matchKey = stem;
                    return true;
                }
            }
            return false;
        }

        private OutputTarget[] BuildOutputTargets(bool combineStereoPairs)
        {
            var indices = new List<int>(channelList.CheckedIndices.Count);
            foreach (int cl in channelList.CheckedIndices)
                indices.Add(cl);

            var targets = new List<OutputTarget>(indices.Count);
            var consumed = new HashSet<int>();

            if (combineStereoPairs)
            {
                var rightByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var rightPrefixByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (int cl in indices)
                {
                    bool isLeft;
                    string matchKey;
                    string chPrefix;
                    if (TryGetStereoMatchKey(channelList.Items[cl].ToString(), out isLeft, out matchKey, out chPrefix) && !isLeft)
                    {
                        if (!rightByKey.ContainsKey(matchKey))
                        {
                            rightByKey[matchKey] = cl;
                            rightPrefixByKey[matchKey] = chPrefix;
                        }
                    }
                }

                foreach (int cl in indices)
                {
                    if (consumed.Contains(cl))
                        continue;
                    string rawName = channelList.Items[cl].ToString();
                    bool isLeft;
                    string matchKey;
                    string leftPrefix;
                    int rightIdx;
                    if (TryGetStereoMatchKey(rawName, out isLeft, out matchKey, out leftPrefix) && isLeft && rightByKey.TryGetValue(matchKey, out rightIdx) && !consumed.Contains(rightIdx))
                    {
                        consumed.Add(cl);
                        consumed.Add(rightIdx);
                        string rightPrefix = rightPrefixByKey[matchKey];
                        string combinedName = (leftPrefix.Length > 0 && rightPrefix.Length > 0)
                            ? string.Format("{0}-{1}-{2}", leftPrefix, rightPrefix, matchKey)
                            : matchKey;
                        string rightRawName = channelList.Items[rightIdx].ToString();
                        targets.Add(new OutputTarget
                        {
                            LeftIndex = cl,
                            RightIndex = rightIdx,
                            DisplayName = combinedName,
                            FileName = SanitizeFileName(combinedName, "Stereo_" + (cl + 1).ToString("D2")) + ".wav",
                            LeftFileName = SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav",
                            RightFileName = SanitizeFileName(rightRawName, (rightIdx + 1).ToString("D2") + "-") + ".wav"
                        });
                        continue;
                    }
                    consumed.Add(cl);
                    targets.Add(new OutputTarget
                    {
                        LeftIndex = cl,
                        DisplayName = rawName,
                        FileName = SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav"
                    });
                }
            }
            else
            {
                foreach (int cl in indices)
                {
                    string rawName = channelList.Items[cl].ToString();
                    targets.Add(new OutputTarget
                    {
                        LeftIndex = cl,
                        DisplayName = rawName,
                        FileName = SanitizeFileName(rawName, (cl + 1).ToString("D2") + "-") + ".wav"
                    });
                }
            }

            return targets.ToArray();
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

            OutputTarget[] targets = BuildOutputTargets(chkStereoPairs.Checked);
            SessionOutputMode sessionMode = (SessionOutputMode)Math.Max(0, cmbSessionMode.SelectedIndex);

            if (!string.IsNullOrEmpty(lastOutputDir) && Directory.Exists(lastOutputDir))
                outputFolderOpener.SelectedPath = lastOutputDir;
            if (outputFolderOpener.ShowDialog() != DialogResult.OK)
                return;
            string selectedRoot = outputFolderOpener.SelectedPath;
            lastOutputDir = selectedRoot;
            SaveLastDirectories(lastCardDir, lastOutputDir, lastSceneDir);

            var subJobs = new List<SplitSubJob>();
            if (sessionMode == SessionOutputMode.SeparateFolders)
            {
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int r = 0; r < gridSdCards.Rows.Count; r++)
                {
                    DataGridViewRow dr = gridSdCards.Rows[r];
                    if (dr.Cells[1].Value == null)
                        continue;
                    string baseName = "SD" + r;
                    if (dr.Cells[1].Tag is uint)
                    {
                        DateTime dt;
                        if (TryDecodeFatDateTime((uint)dr.Cells[1].Tag, out dt))
                            baseName = dt.ToString("yyyy-MM-dd_HHmmss");
                    }
                    if (usedNames.Contains(baseName))
                        baseName = baseName + "_SD" + r;
                    usedNames.Add(baseName);

                    string dp = (string)dr.Cells[6].Value;
                    var sessionFiles = new List<string>();
                    int fileCnt = (int)dr.Cells[4].Value;
                    for (int x = 1; x <= fileCnt; x++)
                    {
                        string fName = Path.Combine(dp, "000000" + Hexify(x) + ".WAV");
                        if (File.Exists(fName))
                            sessionFiles.Add(fName);
                    }
                    if (sessionFiles.Count == 0)
                        continue;

                    subJobs.Add(new SplitSubJob
                    {
                        OutputDirectory = Path.Combine(selectedRoot, baseName),
                        SessionBaseName = baseName,
                        Files = sessionFiles.ToArray(),
                        TotalFrames = (uint)dr.Cells[7].Value
                    });
                }
            }
            else
            {
                string sessionBaseName = GetSessionBaseName();
                string p = (sessionMode == SessionOutputMode.CombineSubfolder)
                    ? Path.Combine(selectedRoot, sessionBaseName)
                    : selectedRoot;
                var files = new string[fileList.Items.Count];
                for (int i = 0; i < fileList.Items.Count; i++)
                    files[i] = fileList.Items[i].ToString();

                subJobs.Add(new SplitSubJob
                {
                    OutputDirectory = p,
                    SessionBaseName = sessionBaseName,
                    Files = files,
                    TotalFrames = totalFrames
                });
            }

            if (subJobs.Count == 0)
            {
                MessageBox.Show("No valid session files found to process.");
                return;
            }

            foreach (SplitSubJob sj in subJobs)
            {
                foreach (OutputTarget t in targets)
                {
                    if ((ulong)sj.TotalFrames * 3UL * (uint)t.ChannelCount + 36UL > uint.MaxValue)
                    {
                        MessageBox.Show(
                            string.Format("Session '{0}' output file '{1}' ({2}) exceeds the 4 GB standard WAV limit.", sj.SessionBaseName, t.FileName, t.IsStereo ? "stereo" : "mono"),
                            "Output Too Large",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        return;
                    }
                }
            }

            int existingCount = 0;
            foreach (SplitSubJob sj in subJobs)
            {
                if (!Directory.Exists(sj.OutputDirectory))
                    Directory.CreateDirectory(sj.OutputDirectory);
                foreach (OutputTarget target in targets)
                {
                    if (File.Exists(Path.Combine(sj.OutputDirectory, target.FileName)))
                        existingCount++;
                }
            }

            bool overwriteExisting = false;
            if (existingCount > 0)
            {
                var choice = MessageBox.Show(
                    string.Format("{0} output file(s) already exist across {1} target folder(s) under:\n{2}\n\nYes: Overwrite existing files\nNo: Skip existing files\nCancel: Abort", existingCount, subJobs.Count, selectedRoot),
                    "Existing Files Found",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (choice == DialogResult.Cancel)
                    return;
                overwriteExisting = (choice == DialogResult.Yes);
            }

            ObjectDelegate del = new ObjectDelegate(writeLog);
            if (subJobs.Count == 1)
                del.Invoke(DateTime.Now + " Saving to " + subJobs[0].OutputDirectory);
            else
                del.Invoke(string.Format("{0} Splitting {1} separate session(s) under {2}", DateTime.Now, subJobs.Count, selectedRoot));

            var job = new SplitJob
            {
                SubJobs = subJobs.ToArray(),
                Targets = targets,
                SampleRate = bitRate1,
                ChannelCount = channels1,
                OverwriteExisting = overwriteExisting,
                ProjectExport = (ProjectExportFormat)Math.Max(0, cmbProjectExport.SelectedIndex)
            };

            bw = new BackgroundWorker();
            bw.WorkerReportsProgress = true;
            bw.WorkerSupportsCancellation = true;
            bw.RunWorkerCompleted += Bw_RunWorkerCompleted;
            bw.ProgressChanged += Bw_Update1;
            bw.DoWork += (obj, e) => DoIt(obj, e, job, del);

            btnAddCard.Enabled = false;
            btnRemoveCard.Enabled = false;
            btnImportX32.Enabled = false;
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

        private sealed class ActiveWriter
        {
            public OutputTarget Target { get; set; }
            public BinaryWriter Writer { get; set; }
            public int MaxAbs { get; set; }
        }

        void DoIt(object sender, DoWorkEventArgs e, SplitJob job, ObjectDelegate del)
        {
            BackgroundWorker worker = (BackgroundWorker)sender;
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
            worker.ReportProgress(0, new Bwu(2, "", tick++, totalFilesAllJobs));

            byte[] block = new byte[bufferFrames * frameSize];
            byte[] intBuf = new byte[bufferFrames * 6]; // up to stereo 24-bit per frame

            foreach (SplitSubJob subJob in job.SubJobs)
            {
                if (worker.CancellationPending)
                {
                    e.Cancel = true;
                    return;
                }

                if (job.SubJobs.Length > 1)
                    del.Invoke(string.Format("{0} === Session {1} -> {2} ===", DateTime.Now, subJob.SessionBaseName, subJob.OutputDirectory));

                var writers = new List<ActiveWriter>(job.Targets.Length);
                try
                {
                    foreach (OutputTarget target in job.Targets)
                    {
                        string outPath = Path.Combine(subJob.OutputDirectory, target.FileName);
                        if (!job.OverwriteExisting && File.Exists(outPath))
                        {
                            totalSkipped++;
                            del.Invoke(DateTime.Now + " Skipped existing file -> " + outPath);
                            continue;
                        }
                        FileMode mode = job.OverwriteExisting ? FileMode.Create : FileMode.CreateNew;
                        if (job.OverwriteExisting)
                        {
                            DeletePeakFilesForAudio(outPath, del);
                            if (target.IsStereo)
                            {
                                if (!string.IsNullOrEmpty(target.LeftFileName))
                                    DeletePeakFilesForAudio(Path.Combine(subJob.OutputDirectory, target.LeftFileName), del);
                                if (!string.IsNullOrEmpty(target.RightFileName))
                                    DeletePeakFilesForAudio(Path.Combine(subJob.OutputDirectory, target.RightFileName), del);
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
                            Write_Wav_Header(aw.Writer, job.SampleRate, numChannels, totalLen, dataLen);
                        }

                        foreach (string f in subJob.Files)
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
                                            int srcOffset = 1 + aw.Target.LeftIndex * 4; // skip low byte, take 3 bytes per channel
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

                                    worker.ReportProgress(0, new Bwu(1, (r + framesRead) + " of " + totalFileFrames, (int)(r + framesRead), (int)totalFileFrames));
                                }

                                worker.ReportProgress(0, new Bwu(1, totalFileFrames + " of " + totalFileFrames, (int)totalFileFrames, -1));
                            }
                            worker.ReportProgress(0, new Bwu(2, tick + " of " + totalFilesAllJobs, tick++, -1));
                            del.Invoke(DateTime.Now + " Complete->" + f);
                        }
                    }
                    else
                    {
                        foreach (string f in subJob.Files)
                        {
                            worker.ReportProgress(0, new Bwu(2, tick + " of " + totalFilesAllJobs, tick++, -1));
                        }
                    }
                }
                finally
                {
                    foreach (ActiveWriter aw in writers)
                    {
                        if (aw.Writer != null)
                            aw.Writer.Dispose();
                    }
                }

                if (writers.Count > 0)
                {
                    del.Invoke(job.SubJobs.Length > 1
                        ? string.Format("--- Peak Levels ({0}) ---", subJob.SessionBaseName)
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
                        del.Invoke(string.Format("  {0}{1}: {2}", aw.Target.DisplayName, mode, peakText));
                    }
                }

                // Always write/update the project file for all selected targets (even when WAVs were skipped)
                if (job.Targets.Length > 0 && job.ProjectExport != ProjectExportFormat.None)
                {
                    switch (job.ProjectExport)
                    {
                        case ProjectExportFormat.ReaperRpp:
                            {
                                string rppPath = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".rpp");
                                WriteReaperProject(rppPath, job, subJob);
                                del.Invoke(DateTime.Now + " Created Reaper project -> " + rppPath);
                                break;
                            }
                        case ProjectExportFormat.Fcpxml:
                            {
                                string fcpxmlPath = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".fcpxml");
                                WriteFcpxmlProject(fcpxmlPath, job, subJob);
                                del.Invoke(DateTime.Now + " Created FCPXML timeline -> " + fcpxmlPath);
                                break;
                            }
                        case ProjectExportFormat.Ardour:
                            {
                                string ardourPath = Path.Combine(subJob.OutputDirectory, subJob.SessionBaseName + ".ardour");
                                WriteArdourProject(ardourPath, job, subJob);
                                del.Invoke(DateTime.Now + " Created Ardour session -> " + ardourPath);
                                break;
                            }
                    }
                }
            }

            sw.Stop();
            del.Invoke(string.Format("{0} Splitting Complete! Wrote {1} file(s), skipped {2}, elapsed {3:mm\\:ss}.", DateTime.Now, totalWritten, totalSkipped, sw.Elapsed));
        }

        private static void DeletePeakFilesForAudio(string wavPath, ObjectDelegate del)
        {
            string dir = Path.GetDirectoryName(wavPath);
            string fileName = Path.GetFileName(wavPath);
            string noExt = Path.GetFileNameWithoutExtension(wavPath);
            string peaksDir = Path.Combine(dir, "peaks");
            string[] candidates = new string[]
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
                        del.Invoke(DateTime.Now + " Removed stale peak file -> " + peakFile);
                    }
                }
                catch
                {
                }
            }
        }

        private static string EscapeRppString(string value)
        {
            return (value ?? "").Replace("\"", "'");
        }

        private static void WriteReaperProject(string rppPath, SplitJob job, SplitSubJob subJob)
        {
            double lengthSec = (double)subJob.TotalFrames / job.SampleRate;
            using (var sw = new StreamWriter(rppPath, false, System.Text.Encoding.UTF8))
            {
                sw.WriteLine("<REAPER_PROJECT 0.1 \"6.0\" 0");
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "  SAMPLERATE {0} 0 0", job.SampleRate));
                foreach (OutputTarget target in job.Targets)
                {
                    string trackName = EscapeRppString(target.DisplayName);
                    string fileName = EscapeRppString(target.FileName);
                    sw.WriteLine("  <TRACK");
                    sw.WriteLine(string.Format("    NAME \"{0}\"", trackName));
                    sw.WriteLine("    <ITEM");
                    sw.WriteLine("      POSITION 0");
                    sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "      LENGTH {0:0.000000}", lengthSec));
                    sw.WriteLine(string.Format("      NAME \"{0}\"", fileName));
                    sw.WriteLine("      <SOURCE WAVE");
                    sw.WriteLine(string.Format("        FILE \"{0}\"", fileName));
                    sw.WriteLine("      >");
                    sw.WriteLine("    >");
                    sw.WriteLine("  >");
                }
                sw.WriteLine(">");
            }
        }

        private static string EscapeXml(string value)
        {
            return System.Security.SecurityElement.Escape(value ?? "");
        }

        private static void WriteFcpxmlProject(string fcpxmlPath, SplitJob job, SplitSubJob subJob)
        {
            string dur = string.Format(CultureInfo.InvariantCulture, "{0}/{1}s", subJob.TotalFrames, job.SampleRate);
            using (var sw = new StreamWriter(fcpxmlPath, false, System.Text.Encoding.UTF8))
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
                sw.WriteLine(string.Format("    <event name=\"{0}\">", EscapeXml(subJob.SessionBaseName)));
                sw.WriteLine(string.Format("      <project name=\"{0}\">", EscapeXml(subJob.SessionBaseName)));
                sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "        <sequence format=\"r1\" duration=\"{0}\" audioRate=\"{1}\">", dur, job.SampleRate));
                sw.WriteLine("          <spine>");
                if (job.Targets.Length > 0)
                {
                    OutputTarget first = job.Targets[0];
                    sw.WriteLine(string.Format("            <asset-clip name=\"{0}\" ref=\"r2\" offset=\"0s\" start=\"0s\" duration=\"{1}\">", EscapeXml(first.DisplayName), dur));
                    for (int i = 1; i < job.Targets.Length; i++)
                    {
                        OutputTarget target = job.Targets[i];
                        sw.WriteLine(string.Format("              <asset-clip name=\"{0}\" ref=\"r{1}\" lane=\"{2}\" offset=\"0s\" start=\"0s\" duration=\"{3}\"/>", EscapeXml(target.DisplayName), i + 2, -i, dur));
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

        private static void WriteArdourProject(string ardourPath, SplitJob job, SplitSubJob subJob)
        {
            using (var sw = new StreamWriter(ardourPath, false, System.Text.Encoding.UTF8))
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

        private void Write_Wav_Header(BinaryWriter b, uint sampleRate, ushort numChannels, uint totalLen, uint dataLen)
        {
            const ushort bitsPerSample = 24;
            ushort blockAlign = (ushort)(numChannels * (bitsPerSample / 8));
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

        private string PromptTextAtEnd(string prompt, string title, string defaultValue)
        {
            using (var form = new Form())
            using (var label = new Label())
            using (var textBox = new TextBox())
            using (var btnOk = new Button())
            using (var btnCancel = new Button())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ClientSize = new System.Drawing.Size(320, 108);

                label.AutoSize = true;
                label.Location = new System.Drawing.Point(12, 12);
                label.Text = prompt;

                textBox.Location = new System.Drawing.Point(12, 34);
                textBox.Size = new System.Drawing.Size(296, 20);
                textBox.Text = defaultValue ?? "";

                btnOk.Text = "OK";
                btnOk.DialogResult = DialogResult.OK;
                btnOk.Location = new System.Drawing.Point(152, 68);
                btnOk.Size = new System.Drawing.Size(75, 23);

                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Location = new System.Drawing.Point(233, 68);
                btnCancel.Size = new System.Drawing.Size(75, 23);

                form.AcceptButton = btnOk;
                form.CancelButton = btnCancel;
                form.Controls.AddRange(new Control[] { label, textBox, btnOk, btnCancel });
                form.Shown += (s, ev) =>
                {
                    textBox.Focus();
                    textBox.SelectionStart = textBox.Text.Length;
                    textBox.SelectionLength = 0;
                };

                return form.ShowDialog(this) == DialogResult.OK ? textBox.Text : null;
            }
        }

        private void RenameSelectedChannel()
        {
            if (channelList.SelectedIndex < 0)
                return;
            int idx = channelList.SelectedIndex;
            int chNum = idx + 1;
            string currentText = channelList.Items[idx].ToString();
            string s = PromptTextAtEnd("Enter name for channel " + chNum.ToString("D2") + ":", "Name Channel " + chNum.ToString("D2"), currentText);
            if (s != null)
            {
                if (s.Length > 0)
                    channelList.Items[idx] = s;
                channelList.SetItemChecked(idx, true);
                if (idx + 1 < channelList.Items.Count)
                    channelList.SelectedIndex = idx + 1;
            }
        }

        private void channelList_DoubleClick(object sender, EventArgs e)
        {
            RenameSelectedChannel();
        }

        private void channelList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                RenameSelectedChannel();
            }
        }

        private void DoIt_Done()
        {
            btnAddCard.Enabled = true;
            btnRemoveCard.Enabled = true;
            btnImportX32.Enabled = true;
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