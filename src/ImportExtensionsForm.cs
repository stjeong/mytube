using System.Drawing;
using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace MyTube;

/// <summary>
/// 확장 가져오기 창. 소스로 "디렉터리 직접 선택 / Microsoft Edge / Chrome"을 고를 수 있고,
/// Edge·Chrome 선택 시 해당 브라우저의 확장 설치 폴더에서 각 확장의 manifest.json을 읽어
/// 설치된 확장 목록을 보여준다. 목록에서 선택(체크)한 확장을 WebView2에 설치한다.
/// </summary>
internal sealed class ImportExtensionsForm : Form
{
    private enum Source
    {
        Directory,
        Edge,
        Chrome
    }

    private readonly CoreWebView2 _coreWebView2;
    private readonly bool _dark;

    private readonly RadioButton _dirRadio;
    private readonly RadioButton _edgeRadio;
    private readonly RadioButton _chromeRadio;
    private readonly ListView _listView;
    private readonly Label _statusLabel;
    private readonly Button _importButton;
    private readonly Button _cancelButton;
    private readonly FlowLayoutPanel _topPanel;
    private readonly Panel _bottomPanel;
    private readonly FlowLayoutPanel _buttonPanel;

    private int _scanGen;

    public ImportExtensionsForm(CoreWebView2 coreWebView2, bool dark)
    {
        _coreWebView2 = coreWebView2;
        _dark = dark;

        Text = "확장 가져오기";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(600, 460);
        MinimumSize = new Size(500, 360);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        Label sourceLabel = new() { Text = "가져올 소스:", AutoSize = true, Margin = new Padding(6, 9, 10, 6) };
        _dirRadio = new RadioButton { Text = "디렉터리 직접 선택", AutoSize = true, Checked = true, Margin = new Padding(4, 6, 16, 6) };
        _edgeRadio = new RadioButton { Text = "Microsoft Edge", AutoSize = true, Margin = new Padding(4, 6, 16, 6) };
        _chromeRadio = new RadioButton { Text = "Chrome", AutoSize = true, Margin = new Padding(4, 6, 8, 6) };
        _dirRadio.CheckedChanged += Source_Changed;
        _edgeRadio.CheckedChanged += Source_Changed;
        _chromeRadio.CheckedChanged += Source_Changed;

        _topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(12, 10, 12, 6)
        };
        _topPanel.Controls.Add(sourceLabel);
        _topPanel.Controls.Add(_dirRadio);
        _topPanel.Controls.Add(_edgeRadio);
        _topPanel.Controls.Add(_chromeRadio);

        _listView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
            BorderStyle = BorderStyle.None
        };
        _listView.Columns.Add("이름", 250);
        _listView.Columns.Add("버전", 90);
        _listView.Columns.Add("ID", 240);

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 8, 0)
        };

        _importButton = new Button { Text = "가져오기", AutoSize = true, Margin = new Padding(6, 9, 12, 9) };
        _cancelButton = new Button { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(6, 9, 4, 9) };
        _importButton.Click += ImportButton_Click;

        _buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false
        };
        _buttonPanel.Controls.Add(_cancelButton);
        _buttonPanel.Controls.Add(_importButton);

        _bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 54 };
        _bottomPanel.Controls.Add(_statusLabel);
        _bottomPanel.Controls.Add(_buttonPanel);

        // Dock=Fill을 먼저 추가해야 Top/Bottom이 공간을 차지하고 나머지를 채운다.
        Controls.Add(_listView);
        Controls.Add(_bottomPanel);
        Controls.Add(_topPanel);

        CancelButton = _cancelButton;

        ApplyTheme(_dark);
        _ = LoadAsync(); // 초기(디렉터리 직접 선택)
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(Handle, _dark);
    }

    private Source CurrentSource =>
        _edgeRadio.Checked ? Source.Edge :
        _chromeRadio.Checked ? Source.Chrome :
        Source.Directory;

    private async void Source_Changed(object? sender, EventArgs e)
    {
        // CheckedChanged는 해제되는 라디오에서도 발생하므로 선택된 것만 처리.
        if (sender is RadioButton { Checked: false })
        {
            return;
        }

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        int gen = ++_scanGen;
        _listView.Items.Clear();

        Source src = CurrentSource;
        if (src == Source.Directory)
        {
            _listView.Enabled = false;
            _statusLabel.Text = "‘가져오기’를 누르면 압축 해제된 확장 폴더(manifest.json 포함)를 선택합니다.";
            return;
        }

        _listView.Enabled = true;
        _statusLabel.Text = "읽는 중...";

        string browserName = src == Source.Edge ? "Microsoft Edge" : "Chrome";
        string root = src == Source.Edge ? EdgeUserData : ChromeUserData;

        List<ExtensionEntry> list = await Task.Run(() => ScanBrowser(root));
        if (gen != _scanGen)
        {
            return; // 그 사이 소스가 바뀜
        }

        _listView.BeginUpdate();
        _listView.Items.Clear();
        foreach (ExtensionEntry ext in list)
        {
            ListViewItem item = new(ext.Name);
            item.SubItems.Add(ext.Version);
            item.SubItems.Add(ext.Id);
            item.Tag = ext.FolderPath;
            if (_dark)
            {
                item.ForeColor = DarkPalette.Text;
            }

            _listView.Items.Add(item);
        }

        _listView.EndUpdate();

        _statusLabel.Text = list.Count > 0
            ? $"{list.Count}개 확장 발견. 가져올 항목을 체크한 뒤 ‘가져오기’를 누르세요."
            : Directory.Exists(root)
                ? $"{browserName}에서 설치된 확장을 찾을 수 없습니다."
                : $"{browserName} 사용자 데이터 폴더를 찾을 수 없습니다.";
    }

    private async void ImportButton_Click(object? sender, EventArgs e)
    {
        if (CurrentSource == Source.Directory)
        {
            using FolderBrowserDialog dialog = new()
            {
                Description = "압축 해제된 확장 폴더 선택 (manifest.json 포함)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            await InstallAsync(new[] { dialog.SelectedPath });
            return;
        }

        List<string> folders = new();
        foreach (ListViewItem item in _listView.CheckedItems)
        {
            if (item.Tag is string path)
            {
                folders.Add(path);
            }
        }

        if (folders.Count == 0)
        {
            MessageBox.Show(this, "가져올 확장을 체크하세요.", "확장 가져오기",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await InstallAsync(folders);
    }

    private async Task InstallAsync(IReadOnlyCollection<string> folders)
    {
        SetBusy(true);
        _statusLabel.Text = "설치 중...";

        int ok = 0;
        List<string> failed = new();
        foreach (string folder in folders)
        {
            try
            {
                // 원본 폴더가 바뀌거나 지워져도 유지되도록 사본으로 설치·기록한다.
                await ExtensionStore.InstallAsync(_coreWebView2.Profile, folder);
                ok++;
            }
            catch (Exception ex)
            {
                failed.Add(Path.GetFileName(folder.TrimEnd('\\', '/')) + ": " + ex.Message);
            }
        }

        SetBusy(false);

        if (failed.Count == 0)
        {
            MessageBox.Show(this, $"{ok}개 확장을 가져왔습니다.", "확장 가져오기",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        string detail = string.Join("\n", failed.Count > 10 ? failed.GetRange(0, 10) : failed);
        MessageBox.Show(this,
            $"{ok}개 설치, {failed.Count}개 실패\n\n{detail}",
            "확장 가져오기", MessageBoxButtons.OK,
            ok > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Error);

        if (ok > 0)
        {
            DialogResult = DialogResult.OK; // 일부라도 설치됐으면 목록 새로고침
            Close();
        }
        else
        {
            _statusLabel.Text = "설치 실패.";
        }
    }

    private void SetBusy(bool busy)
    {
        _dirRadio.Enabled = _edgeRadio.Enabled = _chromeRadio.Enabled = !busy;
        _listView.Enabled = !busy && CurrentSource != Source.Directory;
        _importButton.Enabled = _cancelButton.Enabled = !busy;
        UseWaitCursor = busy;
    }

    // ===== 브라우저 확장 스캔 =====

    private sealed record ExtensionEntry(string Name, string Version, string Id, string FolderPath);

    private static string LocalAppData =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string EdgeUserData =>
        Path.Combine(LocalAppData, "Microsoft", "Edge", "User Data");

    private static string ChromeUserData =>
        Path.Combine(LocalAppData, "Google", "Chrome", "User Data");

    /// <summary>
    /// 브라우저 User Data 아래 모든 프로필의 Extensions에서 확장을 모은다.
    /// 확장당 최신 버전 폴더를 고르고, 프로필 간 중복은 ID로 합친다.
    /// </summary>
    private static List<ExtensionEntry> ScanBrowser(string userDataRoot)
    {
        Dictionary<string, ExtensionEntry> byId = new(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(userDataRoot))
        {
            return new List<ExtensionEntry>();
        }

        foreach (string profile in SafeDirs(userDataRoot))
        {
            string extRoot = Path.Combine(profile, "Extensions");
            if (!Directory.Exists(extRoot))
            {
                continue;
            }

            foreach (string idDir in SafeDirs(extRoot))
            {
                string id = Path.GetFileName(idDir);
                string? bestFolder = null;
                string? bestVer = null;
                foreach (string verDir in SafeDirs(idDir))
                {
                    if (!File.Exists(Path.Combine(verDir, "manifest.json")))
                    {
                        continue;
                    }

                    string ver = Path.GetFileName(verDir);
                    if (bestVer is null || CompareVersion(ver, bestVer) > 0)
                    {
                        bestFolder = verDir;
                        bestVer = ver;
                    }
                }

                if (bestFolder is null)
                {
                    continue;
                }

                ExtensionEntry entry = ReadEntry(bestFolder, id);
                if (!byId.TryGetValue(id, out ExtensionEntry? existing)
                    || CompareVersion(entry.Version, existing.Version) > 0)
                {
                    byId[id] = entry;
                }
            }
        }

        List<ExtensionEntry> list = new(byId.Values);
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static ExtensionEntry ReadEntry(string folder, string id)
    {
        try
        {
            JsonDocumentOptions opt = new()
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")), opt);
            JsonElement root = doc.RootElement;

            string name = root.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? id : id;
            string version = root.TryGetProperty("version", out JsonElement v) ? v.GetString() ?? string.Empty : string.Empty;
            string? locale = root.TryGetProperty("default_locale", out JsonElement dl) ? dl.GetString() : null;

            name = ResolveLocalizedName(name, folder, locale);
            return new ExtensionEntry(name, version, id, folder);
        }
        catch
        {
            // manifest를 못 읽어도 폴더로는 설치를 시도할 수 있도록 ID를 이름으로.
            return new ExtensionEntry(id, string.Empty, id, folder);
        }
    }

    /// <summary>manifest의 name이 "__MSG_key__"면 _locales/&lt;locale&gt;/messages.json에서 해석한다.</summary>
    private static string ResolveLocalizedName(string name, string folder, string? defaultLocale)
    {
        if (!name.StartsWith("__MSG_", StringComparison.Ordinal) || !name.EndsWith("__", StringComparison.Ordinal))
        {
            return name;
        }

        string key = name.Substring(6, name.Length - 8);
        foreach (string locale in CandidateLocales(defaultLocale))
        {
            string msgPath = Path.Combine(folder, "_locales", locale, "messages.json");
            if (!File.Exists(msgPath))
            {
                continue;
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(msgPath));
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase)
                        && prop.Value.ValueKind == JsonValueKind.Object
                        && prop.Value.TryGetProperty("message", out JsonElement msg))
                    {
                        string? value = msg.GetString();
                        if (!string.IsNullOrEmpty(value))
                        {
                            return value;
                        }
                    }
                }
            }
            catch
            {
                // 이 로케일은 건너뛴다.
            }
        }

        return name;
    }

    private static IEnumerable<string> CandidateLocales(string? defaultLocale)
    {
        if (!string.IsNullOrEmpty(defaultLocale))
        {
            yield return defaultLocale;
        }

        yield return "en";
        yield return "en_US";
    }

    private static int CompareVersion(string a, string b)
    {
        int[] pa = ParseVersion(a);
        int[] pb = ParseVersion(b);
        int len = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return string.CompareOrdinal(a, b);
    }

    private static int[] ParseVersion(string s)
    {
        int underscore = s.IndexOf('_'); // Chrome 버전 폴더는 "3.5.1_0" 형태
        if (underscore >= 0)
        {
            s = s[..underscore];
        }

        string[] parts = s.Split('.');
        int[] nums = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            nums[i] = int.TryParse(parts[i], out int x) ? x : 0;
        }

        return nums;
    }

    private void ApplyTheme(bool dark)
    {
        Color back = dark ? DarkPalette.Background : SystemColors.Control;
        Color fore = dark ? DarkPalette.Text : SystemColors.ControlText;

        BackColor = back;
        ForeColor = fore;
        _topPanel.BackColor = back;
        _bottomPanel.BackColor = back;
        _buttonPanel.BackColor = back;
        _statusLabel.ForeColor = fore;

        foreach (Control c in _topPanel.Controls)
        {
            c.ForeColor = fore;
            c.BackColor = back;
        }

        _listView.BackColor = dark ? DarkPalette.Surface : SystemColors.Window;
        _listView.ForeColor = dark ? DarkPalette.Text : SystemColors.WindowText;

        foreach (Button button in new[] { _importButton, _cancelButton })
        {
            if (dark)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = DarkPalette.Surface;
                button.ForeColor = DarkPalette.Text;
                button.FlatAppearance.BorderColor = DarkPalette.Border;
            }
            else
            {
                button.FlatStyle = FlatStyle.Standard;
                button.UseVisualStyleBackColor = true;
                button.ForeColor = SystemColors.ControlText;
            }
        }
    }
}
