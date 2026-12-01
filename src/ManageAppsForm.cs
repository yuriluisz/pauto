using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Pauto
{
    internal sealed class ManageAppsForm : Form
    {
        private readonly Func<List<AudioSessionInfo>> _getAudioSessions;
        private readonly ListBox _configuredList;
        private readonly TextBox _inputBox;
        private readonly ListBox _runningList;
        private readonly CheckBox _autoResumeCheck;
        private readonly NumericUpDown _debounceNumeric;

        public List<string> ResultApps { get; private set; }
        public bool ResultAutoResume { get; private set; }
        public int ResultDebounceMs { get; private set; }

        public ManageAppsForm(AppConfig currentConfig, Func<List<AudioSessionInfo>> getAudioSessions)
        {
            _getAudioSessions = getAudioSessions;

            Text = "pauto — Programas monitorados";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(520, 480);
            Font = new Font("Segoe UI", 9f);

            var introLabel = new Label();
            introLabel.Text = "Além dos navegadores, o pauto pausa o Spotifast quando qualquer programa abaixo emitir som no Windows:";
            introLabel.Location = new Point(14, 12);
            introLabel.Size = new Size(492, 34);

            var configuredLabel = new Label();
            configuredLabel.Text = "Programas monitorados:";
            configuredLabel.Location = new Point(14, 50);
            configuredLabel.AutoSize = true;

            _configuredList = new ListBox();
            _configuredList.Location = new Point(14, 70);
            _configuredList.Size = new Size(370, 120);
            _configuredList.SelectionMode = SelectionMode.One;

            var removeBtn = new Button();
            removeBtn.Text = "Remover";
            removeBtn.Location = new Point(394, 70);
            removeBtn.Size = new Size(112, 28);
            removeBtn.Click += OnRemoveClick;

            var browseBtn = new Button();
            browseBtn.Text = "Procurar .exe...";
            browseBtn.Location = new Point(394, 104);
            browseBtn.Size = new Size(112, 28);
            browseBtn.Click += OnBrowseExeClick;

            _inputBox = new TextBox();
            _inputBox.Location = new Point(14, 198);
            _inputBox.Size = new Size(370, 23);
            _inputBox.KeyDown += OnInputKeyDown;

            var addBtn = new Button();
            addBtn.Text = "Adicionar";
            addBtn.Location = new Point(394, 196);
            addBtn.Size = new Size(112, 26);
            addBtn.Click += OnAddManualClick;

            var runningLabel = new Label();
            runningLabel.Text = "Programas abertos agora (duplo clique para adicionar):";
            runningLabel.Location = new Point(14, 234);
            runningLabel.AutoSize = true;

            _runningList = new ListBox();
            _runningList.Location = new Point(14, 254);
            _runningList.Size = new Size(370, 110);
            _runningList.DoubleClick += OnAddRunningClick;

            var addRunningBtn = new Button();
            addRunningBtn.Text = "+ Adicionar";
            addRunningBtn.Location = new Point(394, 254);
            addRunningBtn.Size = new Size(112, 28);
            addRunningBtn.Click += OnAddRunningClick;

            var refreshBtn = new Button();
            refreshBtn.Text = "Atualizar lista";
            refreshBtn.Location = new Point(394, 288);
            refreshBtn.Size = new Size(112, 28);
            refreshBtn.Click += delegate { RefreshRunningApps(); };

            _autoResumeCheck = new CheckBox();
            _autoResumeCheck.Text = "Retomar Spotifast automaticamente quando o programa parar de emitir som";
            _autoResumeCheck.Location = new Point(14, 376);
            _autoResumeCheck.Size = new Size(492, 22);
            _autoResumeCheck.Checked = currentConfig.AutoResumeForCustomApps;
            _autoResumeCheck.CheckedChanged += delegate
            {
                _debounceNumeric.Enabled = _autoResumeCheck.Checked;
            };

            var debounceLabel = new Label();
            debounceLabel.Text = "Tempo de silêncio antes de retomar (ms):";
            debounceLabel.Location = new Point(32, 405);
            debounceLabel.AutoSize = true;

            _debounceNumeric = new NumericUpDown();
            _debounceNumeric.Location = new Point(268, 402);
            _debounceNumeric.Size = new Size(80, 23);
            _debounceNumeric.Minimum = AppConfig.MinCustomAppDebounceMs;
            _debounceNumeric.Maximum = AppConfig.MaxCustomAppDebounceMs;
            _debounceNumeric.Increment = 250;
            _debounceNumeric.Value = AppConfig.ClampDebounce(currentConfig.CustomAppDebounceMs);
            _debounceNumeric.Enabled = currentConfig.AutoResumeForCustomApps;

            var saveBtn = new Button();
            saveBtn.Text = "Salvar";
            saveBtn.Location = new Point(324, 438);
            saveBtn.Size = new Size(88, 30);
            saveBtn.Click += OnSaveClick;

            var cancelBtn = new Button();
            cancelBtn.Text = "Cancelar";
            cancelBtn.Location = new Point(418, 438);
            cancelBtn.Size = new Size(88, 30);
            cancelBtn.DialogResult = DialogResult.Cancel;

            Controls.Add(introLabel);
            Controls.Add(configuredLabel);
            Controls.Add(_configuredList);
            Controls.Add(removeBtn);
            Controls.Add(browseBtn);
            Controls.Add(_inputBox);
            Controls.Add(addBtn);
            Controls.Add(runningLabel);
            Controls.Add(_runningList);
            Controls.Add(addRunningBtn);
            Controls.Add(refreshBtn);
            Controls.Add(_autoResumeCheck);
            Controls.Add(debounceLabel);
            Controls.Add(_debounceNumeric);
            Controls.Add(saveBtn);
            Controls.Add(cancelBtn);

            CancelButton = cancelBtn;

            for (int i = 0; i < currentConfig.CustomApps.Count; i++)
            {
                AddConfiguredApp(currentConfig.CustomApps[i]);
            }

            RefreshRunningApps();
        }

        private void AddConfiguredApp(string rawName)
        {
            string normalized = SessionClassifier.NormalizeProcessName(rawName);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            if (SessionClassifier.Classify(normalized) == SessionKind.Spotifast)
            {
                MessageBox.Show(
                    "Não é possível adicionar o próprio Spotifast à lista de gatilhos.",
                    "pauto",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            for (int i = 0; i < _configuredList.Items.Count; i++)
            {
                string existing = _configuredList.Items[i].ToString();
                if (string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    _configuredList.SelectedIndex = i;
                    return;
                }
            }

            _configuredList.Items.Add(normalized);
            _configuredList.SelectedIndex = _configuredList.Items.Count - 1;
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OnAddManualClick(sender, EventArgs.Empty);
            }
        }

        private void OnAddManualClick(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_inputBox.Text))
            {
                return;
            }

            AddConfiguredApp(_inputBox.Text);
            _inputBox.Clear();
            _inputBox.Focus();
        }

        private void OnBrowseExeClick(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Selecione o executável do programa";
                dialog.Filter = "Executáveis (*.exe)|*.exe|Todos os arquivos (*.*)|*.*";
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dialog.FileName))
                {
                    string name = Path.GetFileNameWithoutExtension(dialog.FileName);
                    AddConfiguredApp(name);
                }
            }
        }

        private void OnRemoveClick(object sender, EventArgs e)
        {
            if (_configuredList.SelectedIndex >= 0)
            {
                _configuredList.Items.RemoveAt(_configuredList.SelectedIndex);
            }
        }

        private void OnAddRunningClick(object sender, EventArgs e)
        {
            RunningAppEntry entry = _runningList.SelectedItem as RunningAppEntry;
            if (entry != null)
            {
                AddConfiguredApp(entry.ProcessName);
            }
        }

        private void RefreshRunningApps()
        {
            _runningList.Items.Clear();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var entries = new List<RunningAppEntry>();

            // 1. First list apps currently registered in the Windows Audio Mixer
            if (_getAudioSessions != null)
            {
                List<AudioSessionInfo> audioSessions = _getAudioSessions();
                for (int i = 0; i < audioSessions.Count; i++)
                {
                    AudioSessionInfo s = audioSessions[i];
                    string name = SessionClassifier.NormalizeProcessName(s.ProcessName);
                    if (string.IsNullOrEmpty(name) || !seen.Add(name))
                    {
                        continue;
                    }

                    if (SessionClassifier.Classify(name) != SessionKind.Other)
                    {
                        continue;
                    }

                    string tag = s.IsEmittingAudio ? "[tocando som]" : "[no mixer de áudio]";
                    entries.Add(new RunningAppEntry(name, name + "  " + tag));
                }
            }

            // 2. Then list other open windowed apps so user can pick an editor even before playing audio
            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        if (p.MainWindowHandle == IntPtr.Zero)
                        {
                            continue;
                        }

                        string name = SessionClassifier.NormalizeProcessName(p.ProcessName);
                        if (string.IsNullOrEmpty(name) ||
                            string.Equals(name, "pauto", StringComparison.OrdinalIgnoreCase) ||
                            !seen.Add(name))
                        {
                            continue;
                        }

                        if (SessionClassifier.Classify(name) != SessionKind.Other)
                        {
                            continue;
                        }

                        string title = p.MainWindowTitle;
                        string display = string.IsNullOrWhiteSpace(title)
                            ? name
                            : string.Format("{0}  ({1})", name, Truncate(title, 36));
                        entries.Add(new RunningAppEntry(name, display));
                    }
                    catch (Exception)
                    {
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch (Exception)
            {
            }

            for (int i = 0; i < entries.Count; i++)
            {
                _runningList.Items.Add(entries[i]);
            }
        }

        private static string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen)
            {
                return text;
            }

            return text.Substring(0, maxLen - 3) + "...";
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            var list = new List<string>();
            for (int i = 0; i < _configuredList.Items.Count; i++)
            {
                list.Add(_configuredList.Items[i].ToString());
            }

            ResultApps = list;
            ResultAutoResume = _autoResumeCheck.Checked;
            ResultDebounceMs = (int)_debounceNumeric.Value;
            DialogResult = DialogResult.OK;
            Close();
        }

        private sealed class RunningAppEntry
        {
            public string ProcessName { get; private set; }
            public string DisplayText { get; private set; }

            public RunningAppEntry(string processName, string displayText)
            {
                ProcessName = processName;
                DisplayText = displayText;
            }

            public override string ToString()
            {
                return DisplayText;
            }
        }
    }
}
