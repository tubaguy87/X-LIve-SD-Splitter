using System;
using System.Windows.Forms;


namespace X_Live_SD_Splitter
{
    public partial class progressForm : Form
    {
        public event EventHandler CancelRequested;

        public progressForm()
        {
            InitializeComponent();
            Form1.ApplyDarkModeIfEnabled(this);
        }

        public void ResetForRun()
        {
            btnCancel.Enabled = true;
            btnCancel.Text = "Cancel";
            progressBarCurrentFile.Value = progressBarCurrentFile.Minimum;
            progressBarOverall.Value = progressBarOverall.Minimum;
            lblCurrentFileProgress.Text = "Starting...";
            lblOverallProgress.Text = "";
        }

        private static void SetBarValue(ProgressBar bar, int value)
        {
            if (value < bar.Minimum)
                bar.Value = bar.Minimum;
            else if (value > bar.Maximum)
                bar.Value = bar.Maximum;
            else
                bar.Value = value;
        }

        private static void SetBarValue(ProgressBar bar, int value, int maximum)
        {
            bar.Maximum = maximum < bar.Minimum ? bar.Minimum : maximum;
            SetBarValue(bar, value);
        }

        public void SetBar1(int v)
        {
            SetBarValue(progressBarCurrentFile, v);
        }
        public void SetBar1(int v, int x)
        {
            SetBarValue(progressBarCurrentFile, v, x);
        }
        public void SetBar2(int v)
        {
            SetBarValue(progressBarOverall, v);
        }
        public void SetBar2(int v, int x)
        {
            SetBarValue(progressBarOverall, v, x);
        }

        public void SetText1 (string s)
        {
            lblCurrentFileProgress.Text = s;
        }

        public void SetText2(string s)
        {
            lblOverallProgress.Text = s;

        }
        private void progressForm_Load(object sender, EventArgs e)
        {
        }

        private void btnHide_Click(object sender, EventArgs e)
        {
            this.Hide();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            btnCancel.Enabled = false;
            btnCancel.Text = "Cancelling...";
            var handler = CancelRequested;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
