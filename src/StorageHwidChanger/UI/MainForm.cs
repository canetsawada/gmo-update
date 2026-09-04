using StorageHwidChanger.Models;
using StorageHwidChanger.Services;

namespace StorageHwidChanger.UI;

public sealed class MainForm : Form
{
    private readonly HwidManager _manager = new();

    private readonly ListView _volumeList = new();
    private readonly ListView _diskList = new();
    private readonly TextBox _log = new();
    private readonly Button _btnRefresh = new();
    private readonly Button _btnBackup = new();
    private readonly Button _btnApply = new();
    private readonly Button _btnRestore = new();
    private readonly Label _backupStatus = new();

    public MainForm()
    {
        Text = "Storage HWID Changer  (Volume ID / Disk signature / GPT GUID)";
        Width = 940;
        Height = 720;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 560);

        BuildLayout();
        Load += (_, _) => RefreshInventory();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));   // toolbar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));    // volumes
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 30));    // disks
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));   // note
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 28));    // log

        // --- Toolbar ---
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };

        ConfigureButton(_btnRefresh, "Refresh", (_, _) => RefreshInventory());
        ConfigureButton(_btnBackup, "Backup now", (_, _) => DoBackup());
        ConfigureButton(_btnApply, "Apply random (spoof)", (_, _) => DoApply());
        ConfigureButton(_btnRestore, "Restore from backup", (_, _) => DoRestore());

        _backupStatus.AutoSize = true;
        _backupStatus.Margin = new Padding(16, 12, 0, 0);
        _backupStatus.ForeColor = Color.DimGray;

        toolbar.Controls.AddRange(new Control[]
        {
            _btnRefresh, _btnBackup, _btnApply, _btnRestore, _backupStatus
        });

        // --- Volume list ---
        ConfigureListView(_volumeList,
            ("Drive", 70), ("Volume ID", 110), ("File system", 100),
            ("Label", 160), ("Size", 110), ("Type", 90));
        var volGroup = Wrap(_volumeList, "Volumes  (rewritable Volume ID / serial)");

        // --- Disk list ---
        ConfigureListView(_diskList,
            ("Disk", 60), ("Style", 70), ("Unique ID (signature / GUID)", 300),
            ("Firmware serial (read-only)", 200), ("Model", 180));
        var diskGroup = Wrap(_diskList, "Physical disks  (rewritable MBR signature / GPT GUID)");

        // --- Note ---
        var note = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(150, 80, 0),
            Text = "Note: the drive's firmware serial number is read-only and is NOT changed by this tool. " +
                   "Only OS-level identifiers (Volume ID, MBR signature, GPT GUID) are rewritten. Back up before applying."
        };

        // --- Log ---
        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Dock = DockStyle.Fill;
        _log.Font = new Font(FontFamily.GenericMonospace, 9f);
        _log.BackColor = Color.FromArgb(24, 24, 24);
        _log.ForeColor = Color.Gainsboro;

        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(volGroup, 0, 1);
        root.Controls.Add(diskGroup, 0, 2);
        root.Controls.Add(note, 0, 3);
        root.Controls.Add(Wrap(_log, "Activity log"), 0, 4);

        Controls.Add(root);
        UpdateBackupStatus();
    }

    private static void ConfigureButton(Button b, string text, EventHandler onClick)
    {
        b.Text = text;
        b.AutoSize = true;
        b.Height = 32;
        b.Margin = new Padding(4, 4, 4, 4);
        b.Padding = new Padding(8, 0, 8, 0);
        b.Click += onClick;
    }

    private static void ConfigureListView(ListView lv, params (string Header, int Width)[] columns)
    {
        lv.View = View.Details;
        lv.CheckBoxes = true;
        lv.FullRowSelect = true;
        lv.GridLines = true;
        lv.Dock = DockStyle.Fill;
        foreach (var (header, width) in columns)
            lv.Columns.Add(header, width);
    }

    private static GroupBox Wrap(Control inner, string title)
    {
        var group = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(6) };
        group.Controls.Add(inner);
        return group;
    }

    // ---------------- Actions ----------------

    private void RefreshInventory()
    {
        RunGuarded("Refresh", () =>
        {
            _manager.Refresh();

            _volumeList.Items.Clear();
            foreach (var v in _manager.Volumes)
            {
                var item = new ListViewItem(v.DriveLetter) { Tag = v, Checked = !v.IsRemovable && v.IsReady };
                item.SubItems.Add(v.IsReady ? v.SerialText : "-");
                item.SubItems.Add(v.FileSystem ?? "-");
                item.SubItems.Add(v.Label ?? "");
                item.SubItems.Add(v.IsReady ? FormatSize(v.TotalSizeBytes) : "-");
                item.SubItems.Add(v.IsRemovable ? "Removable" : "Fixed");
                _volumeList.Items.Add(item);
            }

            _diskList.Items.Clear();
            foreach (var d in _manager.Disks)
            {
                var item = new ListViewItem(d.Index.ToString()) { Tag = d, Checked = true };
                item.SubItems.Add(d.PartitionStyle.ToString());
                item.SubItems.Add(d.IdText);
                item.SubItems.Add(string.IsNullOrWhiteSpace(d.FirmwareSerial) ? "-" : d.FirmwareSerial);
                item.SubItems.Add(d.Model ?? "");
                _diskList.Items.Add(item);
            }

            Log($"Found {_manager.Volumes.Count} volume(s) and {_manager.Disks.Count} disk(s).");
        });
    }

    private void DoBackup()
    {
        RunGuarded("Backup", () =>
        {
            var profile = _manager.CreateBackup(CheckedVolumes(), CheckedDisks());
            profile.Save(BackupProfile.DefaultPath);
            Log($"Backup saved: {BackupProfile.DefaultPath} " +
                $"({profile.Volumes.Count} volume(s), {profile.Disks.Count} disk(s)).");
            UpdateBackupStatus();
        });
    }

    private void DoApply()
    {
        var vols = CheckedVolumes().ToList();
        var disks = CheckedDisks().ToList();
        if (vols.Count == 0 && disks.Count == 0)
        {
            MessageBox.Show("Select at least one volume or disk.", "Nothing selected",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Always auto-backup first so the change is reversible ("temporary").
        if (!File.Exists(BackupProfile.DefaultPath))
        {
            _manager.CreateBackup(_manager.Volumes, _manager.Disks).Save(BackupProfile.DefaultPath);
            Log($"Auto-backup saved before applying: {BackupProfile.DefaultPath}");
            UpdateBackupStatus();
        }

        var confirm = MessageBox.Show(
            $"Apply new RANDOM identifiers to {vols.Count} volume(s) and {disks.Count} disk(s)?\n\n" +
            "Originals are saved in the backup and can be restored. A reboot is recommended afterwards.",
            "Confirm apply", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
            return;

        RunGuarded("Apply", () =>
        {
            _manager.RandomizeAll(vols, disks, Log);
            Log("Apply complete. A reboot is recommended for all changes to take full effect.");
            RefreshInventory();
        });
    }

    private void DoRestore()
    {
        string path = BackupProfile.DefaultPath;
        if (!File.Exists(path))
        {
            using var ofd = new OpenFileDialog { Filter = "Backup JSON|*.json|All files|*.*" };
            if (ofd.ShowDialog(this) != DialogResult.OK)
                return;
            path = ofd.FileName;
        }

        RunGuarded("Restore", () =>
        {
            var profile = BackupProfile.Load(path);
            Log($"Restoring from {path} (created {profile.CreatedUtc:u}).");
            _manager.Restore(profile, Log);
            Log("Restore complete. A reboot is recommended.");
            RefreshInventory();
        });
    }

    // ---------------- Helpers ----------------

    private IEnumerable<VolumeInfo> CheckedVolumes()
        => _volumeList.CheckedItems.Cast<ListViewItem>().Select(i => (VolumeInfo)i.Tag!);

    private IEnumerable<PhysicalDiskInfo> CheckedDisks()
        => _diskList.CheckedItems.Cast<ListViewItem>().Select(i => (PhysicalDiskInfo)i.Tag!);

    private void RunGuarded(string action, Action body)
    {
        try
        {
            UseWaitCursor = true;
            body();
        }
        catch (Exception ex)
        {
            Log($"[error] {action}: {ex.Message}");
            MessageBox.Show(ex.Message, $"{action} failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void UpdateBackupStatus()
    {
        _backupStatus.Text = File.Exists(BackupProfile.DefaultPath)
            ? $"Backup: {BackupProfile.DefaultPath}"
            : "Backup: none yet";
    }

    private void Log(string message)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
        if (_log.InvokeRequired)
            _log.BeginInvoke(() => _log.AppendText(line));
        else
            _log.AppendText(line);
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double size = bytes;
        int u = 0;
        while (size >= 1024 && u < units.Length - 1) { size /= 1024; u++; }
        return $"{size:0.#} {units[u]}";
    }
}
