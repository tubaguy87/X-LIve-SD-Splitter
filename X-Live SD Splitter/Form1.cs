using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using XLiveCore;

namespace X_Live_SD_Splitter
{
    public partial class Form1 : Form
    {
        private progressForm pf = new progressForm();
        private CancellationTokenSource splitCts;

        private uint totalFrames;
        private uint bitRate1;
        private int channels1;
        private bool isValidated;

        private string lastCardDir;
        private string lastOutputDir;
        private string lastSceneDir;
        private string pendingScenePath;
        private string lastImportedSceneName;

        public Form1()
        {
            InitializeComponent();
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            DateTime buildTime = new DateTime(2000, 1, 1).AddDays(version.Build).AddSeconds(version.Revision * 2);
            Text = $"XLive SD Splitter  v{version.Major}.{version.Minor}.{version.Build}-{version.Revision} ({buildTime:yyyy-MM-dd HH:mm})";
            LoadLastDirectories(out lastCardDir, out lastOutputDir, out lastSceneDir);
            cmbProjectExport.SelectedIndex = 1; // Default: Reaper (.rpp)
            cmbSessionMode.SelectedIndex = 1;   // Default: Combine (subfolder)
            RefreshPresetList();
            EnableDropRecursive(this);
            ApplyDarkModeIfEnabled(this);
        }

        internal static void ApplyDarkModeIfEnabled(Control root)
        {
            if (!Application.IsDarkModeEnabled || root == null)
                return;

            var btnBg = System.Drawing.Color.FromArgb(52, 52, 52);
            var btnHover = System.Drawing.Color.FromArgb(70, 70, 70);
            var btnBorder = System.Drawing.Color.FromArgb(95, 95, 95);
            var surfaceBg = System.Drawing.Color.FromArgb(32, 32, 32);
            var cellBg = System.Drawing.Color.FromArgb(40, 40, 40);
            var headerBg = System.Drawing.Color.FromArgb(48, 48, 48);
            var fg = System.Drawing.Color.FromArgb(240, 240, 240);

            void StyleControl(Control c)
            {
                if (c is Button btn)
                {
                    btn.UseVisualStyleBackColor = false;
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.BackColor = btnBg;
                    btn.ForeColor = fg;
                    btn.FlatAppearance.BorderColor = btnBorder;
                    btn.FlatAppearance.MouseOverBackColor = btnHover;
                }
                else if (c is DataGridView grid)
                {
                    grid.EnableHeadersVisualStyles = false;
                    grid.BackgroundColor = surfaceBg;
                    grid.GridColor = System.Drawing.Color.FromArgb(68, 68, 68);
                    grid.ColumnHeadersDefaultCellStyle.BackColor = headerBg;
                    grid.ColumnHeadersDefaultCellStyle.ForeColor = fg;
                    grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = headerBg;
                    grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = fg;
                    grid.DefaultCellStyle.BackColor = cellBg;
                    grid.DefaultCellStyle.ForeColor = fg;
                    grid.DefaultCellStyle.SelectionBackColor = System.Drawing.Color.FromArgb(0, 102, 180);
                    grid.DefaultCellStyle.SelectionForeColor = System.Drawing.Color.White;
                }
                else if (c is TextBox tb && tb.ReadOnly)
                {
                    tb.BackColor = surfaceBg;
                    tb.ForeColor = fg;
                }
                foreach (Control child in c.Controls)
                    StyleControl(child);
            }

            StyleControl(root);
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
                EnableDropRecursive(child);
        }

        #region AppData & Last Directories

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

        private static string GetLastDirsFilePath() => Path.Combine(GetAppDataDirectory(), "lastdirs.txt");

        private static void LoadLastDirectories(out string cardDir, out string outputDir, out string sceneDir)
        {
            cardDir = null;
            outputDir = null;
            sceneDir = null;
            try
            {
                string file = GetLastDirsFilePath();
                if (!File.Exists(file)) return;
                string[] lines = File.ReadAllLines(file);
                if (lines.Length > 0 && Directory.Exists(lines[0])) cardDir = lines[0];
                if (lines.Length > 1 && Directory.Exists(lines[1])) outputDir = lines[1];
                if (lines.Length > 2 && Directory.Exists(lines[2])) sceneDir = lines[2];
            }
            catch
            {
            }
        }

        private static void SaveLastDirectories(string cardDir, string outputDir, string sceneDir)
        {
            try
            {
                File.WriteAllLines(GetLastDirsFilePath(), new[]
                {
                    cardDir ?? "",
                    outputDir ?? "",
                    sceneDir ?? ""
                });
            }
            catch
            {
            }
        }

        #endregion

        #region Channel Presets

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

        private string GetSelectedPresetFilePath()
        {
            if (presetCombo.SelectedItem == null) return null;
            string name = presetCombo.SelectedItem.ToString();
            if (string.IsNullOrWhiteSpace(name)) return null;
            string safeName = XLiveSession.SanitizeFileName(name, null);
            if (string.IsNullOrEmpty(safeName)) return null;
            return Path.Combine(GetPresetDirectory(), safeName + ".txt");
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

            string safeName = XLiveSession.SanitizeFileName(name, "Preset");
            string filePath = Path.Combine(GetPresetDirectory(), safeName + ".txt");
            var lines = new List<string>(channelList.Items.Count);
            for (int i = 0; i < channelList.Items.Count; i++)
            {
                string isChecked = channelList.GetItemChecked(i) ? "1" : "0";
                string chName = (channelList.Items[i].ToString() ?? "").Replace('\t', ' ');
                lines.Add($"{i}\t{isChecked}\t{chName}");
            }
            File.WriteAllLines(filePath, lines);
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

                string[] parts = line.Split('\t', 3);
                if (parts.Length == 3 && int.TryParse(parts[0], out int idx) && (parts[1] == "0" || parts[1] == "1"))
                {
                    if (idx >= 0 && idx < channelList.Items.Count)
                    {
                        if (!string.IsNullOrEmpty(parts[2]))
                            channelList.Items[idx] = parts[2];
                        channelList.SetItemChecked(idx, parts[1] == "1");
                    }
                    continue;
                }

                // Legacy format fallback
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
                if (!matched && int.TryParse(trimmed, out idx) && idx >= 0 && idx < channelList.Items.Count)
                    channelList.SetItemChecked(idx, true);
            }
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
            string newName = PromptTextAtEnd("Enter new name for this preset:", "Rename Preset", currentName);
            if (string.IsNullOrWhiteSpace(newName) || newName == currentName)
                return;

            string safeNew = XLiveSession.SanitizeFileName(newName, "Preset");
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
                $"Delete the preset \"{presetCombo.SelectedItem}\"? This cannot be undone.",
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

        #endregion

        #region Card Management & Drag-Drop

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

        private void btnRemoveCard_Click(object sender, EventArgs e) => RemoveSelectedCards();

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

        private bool AddCardFromFile(string filePath)
        {
            if (!XLiveSession.TryReadHeader(filePath, out XLiveSessionHeader header))
                return false;

            channels1 = header.Channels;
            bitRate1 = header.SampleRate;
            int rowIdx = gridSdCards.Rows.Add(
                "SD" + gridSdCards.RowCount,
                XLiveSession.FormatSessionTimestamp(header.SessionId),
                header.Channels,
                (int)header.SampleRate,
                header.FileCount,
                (float)header.DurationSeconds,
                header.DirectoryPath,
                header.TotalFrames);
            gridSdCards.Rows[rowIdx].Cells[1].Tag = header.SessionId;
            gridSdCards.Rows[rowIdx].Cells[4].Tag = header.MarkerField;
            isValidated = false;
            return true;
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
                uint ta = a.Cells[1].Tag is uint ua ? ua : 0u;
                uint tb = b.Cells[1].Tag is uint ub ? ub : 0u;
                return ta.CompareTo(tb);
            });
            gridSdCards.Rows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Cells[0].Value = "SD" + i;
                gridSdCards.Rows.Add(rows[i]);
            }
        }

        private string GetSessionBaseName()
        {
            if (gridSdCards.Rows.Count > 0 && gridSdCards.Rows[0].Cells[1].Tag is uint ts)
                return XLiveSession.FormatSessionFolderName(ts);
            return "XLive_Session";
        }

        private void gridSdCards_RowsAdded(object sender, DataGridViewRowsAddedEventArgs e) => isValidated = false;
        private void gridSdCards_RowsRemoved(object sender, DataGridViewRowsRemovedEventArgs e) => isValidated = false;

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
                if (row.Cells[6].Value is string dir)
                    existingDirs.Add(dir);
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
                        toAdd.Add(path);
                    else if (string.Equals(ext, ".scn", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(ext, ".bak", StringComparison.OrdinalIgnoreCase))
                        droppedScene = path;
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
                        if (!foundAnyBin && X32SceneParser.ScanFolder(path).Count > 0)
                            droppedSceneFolder = path;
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
                    ApplyX32Scene(droppedScene);
                else
                {
                    pendingScenePath = droppedScene;
                    WriteLog($"{DateTime.Now} Queued X32 scene (will apply after Validate): {Path.GetFileName(droppedScene)}");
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

        #endregion

        #region Validate & X32 Scene Import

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
                channelList.Items.Add(x.ToString("D2") + "-", true);

            foreach (DataGridViewRow dr in gridSdCards.Rows)
            {
                if (dr.Cells[1].Value == null)
                    continue;
                int cardChannels = (int)dr.Cells[2].Value;
                int cardSampleRate = (int)dr.Cells[3].Value;
                if (cardChannels != expectedChannels || cardSampleRate != expectedSampleRate)
                {
                    MessageBox.Show(
                        $"Card mismatch: expected {expectedChannels} ch @ {expectedSampleRate} Hz, found {cardChannels} ch @ {cardSampleRate} Hz.",
                        "Validate",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                if (dr.Cells[4].Tag is uint s6 && s6 != 0)
                    WriteLog($"{DateTime.Now} Note: {dr.Cells[0].Value} has non-zero header field s6={s6} (possible markers/metadata).");

                totalFrames += (uint)dr.Cells[7].Value;
                string dp = (string)dr.Cells[6].Value;
                var wavFiles = XLiveSession.GetWavFilePaths(dp, (int)dr.Cells[4].Value, out List<string> missing);
                foreach (string fName in wavFiles)
                    fileList.Items.Add(fName);
                foreach (string miss in missing)
                    MessageBox.Show("File " + miss + " is invalid");
            }

            TimeSpan t = TimeSpan.FromSeconds((double)totalFrames / bitRate1);
            string answer = $"{(int)t.TotalHours:D2}h:{t.Minutes:D2}m:{t.Seconds:D2}s:{t.Milliseconds:D3}ms";
            summaryTextBox.Text = $"Total Frames: {totalFrames} Total Time: {answer}";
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
                dlg.UseDescriptionForTitle = true;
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

            string chosenFile = scenes.Count == 1 ? scenes[0].FilePath : ShowX32ScenePicker(scenes);
            if (string.IsNullOrEmpty(chosenFile))
                return;

            if (channelList.Items.Count > 0)
                ApplyX32Scene(chosenFile);
            else
            {
                pendingScenePath = chosenFile;
                WriteLog($"{DateTime.Now} Queued X32 scene (will apply after Validate): {Path.GetFileName(chosenFile)}");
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
                form.Text = $"Select X32 Scene ({scenes.Count} found)";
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

                void Populate()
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
                            continue;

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
                }

                txtFilter.TextChanged += (s, ev) => Populate();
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
                ApplyDarkModeIfEnabled(form);
                Populate();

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
                    channelList.Items[i] = res.CardChannelNames[i];
                WriteLog($"{DateTime.Now} Imported X32 scene \"{res.SceneName}\" ({res.NamedChannelCount} named channels, CARD: {res.CardRoutingSummary})");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not parse X32 scene:\n" + ex.Message, "Import X32 Scene", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        #endregion

        #region Splitting (async/await)

        private async void btnProcess_Click(object sender, EventArgs ef)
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

            var allNames = new List<string>(channelList.Items.Count);
            foreach (object item in channelList.Items)
                allNames.Add(item.ToString());
            var selectedIndices = new List<int>(channelList.CheckedIndices.Count);
            foreach (int cl in channelList.CheckedIndices)
                selectedIndices.Add(cl);

            OutputTarget[] targets = WavSplitter.BuildOutputTargets(allNames, selectedIndices, chkStereoPairs.Checked);
            SessionOutputMode sessionMode = (SessionOutputMode)Math.Max(0, cmbSessionMode.SelectedIndex);

            outputFolderOpener.UseDescriptionForTitle = true;
            outputFolderOpener.Description = "Select output folder for split WAV files";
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
                    string baseName = dr.Cells[1].Tag is uint ts
                        ? XLiveSession.FormatSessionFolderName(ts, "SD" + r)
                        : "SD" + r;
                    if (usedNames.Contains(baseName))
                        baseName = $"{baseName}_SD{r}";
                    usedNames.Add(baseName);

                    string dp = (string)dr.Cells[6].Value;
                    var sessionFiles = XLiveSession.GetWavFilePaths(dp, (int)dr.Cells[4].Value, out _);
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
                string p = sessionMode == SessionOutputMode.CombineSubfolder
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
                            $"Session '{sj.SessionBaseName}' output file '{t.FileName}' ({(t.IsStereo ? "stereo" : "mono")}) exceeds the 4 GB standard WAV limit.",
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
                    $"{existingCount} output file(s) already exist across {subJobs.Count} target folder(s) under:\n{selectedRoot}\n\nYes: Overwrite existing files\nNo: Skip existing files\nCancel: Abort",
                    "Existing Files Found",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (choice == DialogResult.Cancel)
                    return;
                overwriteExisting = choice == DialogResult.Yes;
            }

            if (subJobs.Count == 1)
                WriteLog($"{DateTime.Now} Saving to {subJobs[0].OutputDirectory}");
            else
                WriteLog($"{DateTime.Now} Splitting {subJobs.Count} separate session(s) under {selectedRoot}");

            var job = new SplitJob
            {
                SubJobs = subJobs.ToArray(),
                Targets = targets,
                SampleRate = bitRate1,
                ChannelCount = channels1,
                OverwriteExisting = overwriteExisting,
                ProjectExport = (ProjectExportFormat)Math.Max(0, cmbProjectExport.SelectedIndex)
            };

            SetUiBusy(true);
            splitCts = new CancellationTokenSource();
            if (pf.IsDisposed)
                pf = new progressForm();
            pf.CancelRequested -= Pf_CancelRequested;
            pf.CancelRequested += Pf_CancelRequested;
            pf.ResetForRun();
            pf.Show();

            var progress = new Progress<SplitProgress>(UpdateProgress);

            try
            {
                await WavSplitter.SplitAsync(job, progress, WriteLog, splitCts.Token);
            }
            catch (OperationCanceledException)
            {
                WriteLog($"{DateTime.Now} Splitting cancelled.");
            }
            catch (Exception ex)
            {
                WriteLog($"{DateTime.Now} Error: {ex.Message}");
                MessageBox.Show("An error occurred while splitting:\n" + ex.Message, "Split Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                splitCts.Dispose();
                splitCts = null;
                if (pf != null && !pf.IsDisposed)
                {
                    pf.CancelRequested -= Pf_CancelRequested;
                    pf.Close();
                }
                SetUiBusy(false);
            }
        }

        private void Pf_CancelRequested(object sender, EventArgs e)
        {
            splitCts?.Cancel();
        }

        private void UpdateProgress(SplitProgress p)
        {
            if (p == null || pf == null || pf.IsDisposed)
                return;
            if (p.Bar == 1)
            {
                if (p.Maximum >= 0) pf.SetBar1(p.Value, p.Maximum);
                else if (p.Value >= 0) pf.SetBar1(p.Value);
                if (!string.IsNullOrEmpty(p.Text)) pf.SetText1(p.Text);
            }
            else if (p.Bar == 2)
            {
                if (p.Maximum >= 0) pf.SetBar2(p.Value, p.Maximum);
                else if (p.Value >= 0) pf.SetBar2(p.Value);
                if (!string.IsNullOrEmpty(p.Text)) pf.SetText2(p.Text);
            }
        }

        private void SetUiBusy(bool busy)
        {
            bool enabled = !busy;
            btnAddCard.Enabled = enabled;
            btnRemoveCard.Enabled = enabled;
            btnImportX32.Enabled = enabled;
            btnValidate.Enabled = enabled;
            btnProcess.Enabled = enabled;
            btnCheckAllChannels.Enabled = enabled;
            btnClearAllChannels.Enabled = enabled;
            gridSdCards.Enabled = enabled;
        }

        #endregion

        #region Channel List & Logging

        private void WriteLog(string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(WriteLog), text);
                return;
            }
            logBox.AppendText(text + "\r\n");
        }

        private void btnCheckAllChannels_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < channelList.Items.Count; i++)
                channelList.SetItemChecked(i, true);
        }

        private void btnClearAllChannels_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < channelList.Items.Count; i++)
                channelList.SetItemChecked(i, false);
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
                ApplyDarkModeIfEnabled(form);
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
            string s = PromptTextAtEnd($"Enter name for channel {chNum:D2}:", $"Name Channel {chNum:D2}", currentText);
            if (s != null)
            {
                if (s.Length > 0)
                    channelList.Items[idx] = s;
                channelList.SetItemChecked(idx, true);
                if (idx + 1 < channelList.Items.Count)
                    channelList.SelectedIndex = idx + 1;
            }
        }

        private void channelList_DoubleClick(object sender, EventArgs e) => RenameSelectedChannel();

        private void channelList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                RenameSelectedChannel();
            }
        }

        #endregion
    }
}
