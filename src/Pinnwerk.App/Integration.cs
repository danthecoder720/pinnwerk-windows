using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Übergabe von einer zweiten Pinnwerk-Instanz an die laufende: „Senden an“, --note, Doppelstart.
/// Die zweite Instanz legt eine kleine JSON-Datei in den Ordner „Eingang“ und beendet sich.
static class Incoming
{
    public sealed record Request(string? Note, List<string> Files, bool Activate);

    public static string Folder(string storeFolder) => Path.Combine(storeFolder, "Eingang");

    public static void Write(string storeFolder, Request r)
    {
        var dir = Folder(storeFolder);
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, Guid.NewGuid() + ".tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(r));
        File.Move(tmp, Path.ChangeExtension(tmp, ".json"));
    }

    public static List<Request> Take(string storeFolder)
    {
        var list = new List<Request>();
        var dir = Folder(storeFolder);
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(File.GetCreationTimeUtc))
        {
            try
            {
                if (JsonSerializer.Deserialize<Request>(File.ReadAllText(f)) is Request r) list.Add(r with { Files = r.Files ?? new() });
                File.Delete(f);
            }
            catch (IOException) { }      // wird gerade noch geschrieben: beim nächsten Mal
            catch (JsonException) { try { File.Delete(f); } catch (IOException) { } }
        }
        return list;
    }
}

/// Kleines Fenster für die Schnell-Notiz (Strg+Alt+N, auch wenn Pinnwerk im Hintergrund ist).
sealed class QuickNoteWindow : Window
{
    public readonly TextBox Text = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110,
        Watermark = "Gedanke, Link oder Aufgabe …", VerticalContentAlignment = VerticalAlignment.Top,
    };
    public readonly ComboBox Target = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    public event Action<string, Guid?>? Submitted;

    public QuickNoteWindow(IEnumerable<Board> boards, Guid? current, string initial)
    {
        Title = "Schnell-Notiz";
        Width = 440; SizeToContent = SizeToContent.Height;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this[!BackgroundProperty] = new DynamicResourceExtension("SolidBackgroundFillColorBaseBrush");
        var list = boards.ToList();
        foreach (var b in list) Target.Items.Add(new ComboBoxItem { Content = b.Name, Tag = b.Id });
        Target.SelectedIndex = Math.Max(0, list.FindIndex(b => b.Id == current));
        Text.Text = initial;

        var stack = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
        stack.Children.Add(new TextBlock { Text = "Schnell-Notiz", FontSize = 16, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(Text);
        stack.Children.Add(new TextBlock { Text = "Enter legt ab, Umschalt+Enter macht eine neue Zeile, Esc schließt.", FontSize = 11, Opacity = 0.6, Margin = new Thickness(0, -4, 0, 0) });
        var row = new DockPanel();
        var label = new TextBlock { Text = "In „Unsortiert“ von", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Opacity = 0.75 };
        DockPanel.SetDock(label, Dock.Left);
        row.Children.Add(label);
        row.Children.Add(Target);
        if (list.Count > 0) stack.Children.Add(row);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Abbrechen" };
        cancel.Click += (_, _) => Close();
        var ok = new Button { Content = "Ablegen" };
        ok.Classes.Add("accent");
        ok.Click += (_, _) => Submit();
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        stack.Children.Add(buttons);
        Content = stack;

        Text.AddHandler(KeyDownEvent, (object? _, KeyEventArgs e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { Submit(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) => { Activate(); Text.Focus(); Text.CaretIndex = Text.Text?.Length ?? 0; };
    }

    void Submit()
    {
        var t = (Text.Text ?? "").Trim();
        if (t.Length == 0) { Close(); return; }
        Submitted?.Invoke(t, (Target.SelectedItem as ComboBoxItem)?.Tag as Guid?);
        Close();
    }
}

sealed partial class MainWindow
{
    QuickNoteWindow? quickNote;
    FileSystemWatcher? incomingWatcher;
    bool hotkeyRegistered;
    Win32Properties.CustomWndProcHookCallback? wndProc;
    const int HotkeyId = 0x504E;     // „PN“

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    void StartIntegration()
    {
        if (readOnly || opt.SelfTest) return;
        // Eingang: Übergaben von „Senden an“ und weiteren Starts.
        try
        {
            var dir = Incoming.Folder(store.Folder);
            Directory.CreateDirectory(dir);
            incomingWatcher = new FileSystemWatcher(dir, "*.json") { EnableRaisingEvents = true };
            incomingWatcher.Created += (_, _) => Dispatcher.UIThread.Post(async () => { await Task.Delay(150); ProcessIncoming(); });
            incomingWatcher.Renamed += (_, _) => Dispatcher.UIThread.Post(async () => { await Task.Delay(150); ProcessIncoming(); });
        }
        catch (Exception) { incomingWatcher = null; }
        ProcessIncoming();
        UpdateHotkey();
    }

    void StopIntegration()
    {
        incomingWatcher?.Dispose();
        incomingWatcher = null;
        if (hotkeyRegistered && TryGetPlatformHandle()?.Handle is IntPtr h) UnregisterHotKey(h, HotkeyId);
        hotkeyRegistered = false;
    }

    /// Strg+Alt+N systemweit (nur Windows). Ist das Kürzel schon von einem anderen Programm belegt, sagt Pinnwerk das.
    void UpdateHotkey()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not IntPtr hwnd) return;
        if (wndProc is null)
        {
            wndProc = (IntPtr _, uint msg, IntPtr wParam, IntPtr _, ref bool handled) =>
            {
                if (msg == 0x0312 && wParam.ToInt32() == HotkeyId) { handled = true; Dispatcher.UIThread.Post(() => OpenQuickNote()); }
                return IntPtr.Zero;
            };
            Win32Properties.AddWndProcHookCallback(this, wndProc);
        }
        if (ed.Data.Settings.QuickNote && !hotkeyRegistered)
        {
            hotkeyRegistered = RegisterHotKey(hwnd, HotkeyId, 0x0001 | 0x0002 | 0x4000, 0x4E); // Alt | Strg | ohne Wiederholung, N
            if (!hotkeyRegistered) ShowNotice("Strg+Alt+N ist schon von einem anderen Programm belegt. Die Schnell-Notiz geht über Neu → Schnell-Notiz.");
        }
        else if (!ed.Data.Settings.QuickNote && hotkeyRegistered)
        {
            UnregisterHotKey(hwnd, HotkeyId);
            hotkeyRegistered = false;
        }
    }

    void ProcessIncoming()
    {
        var requests = Incoming.Take(store.Folder);
        if (requests.Count == 0) return;
        foreach (var r in requests)
        {
            if (r.Note is { Length: > 0 } note) AddQuickNote(note);
            if (r.Files.Count > 0) ReceiveFiles(r.Files);
        }
        BringToFront();
    }

    void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle()?.Handle is IntPtr h) SetForegroundWindow(h);
    }

    Board InboxTarget(Guid? preferred = null)
    {
        if (ed.Data.Find(preferred) is Board p) return p;
        if (ed.Board is Board b) return b;
        if (ed.Data.Find(ed.Data.LastBoardId) is Board last) return last;
        if (ed.Data.Children(null).FirstOrDefault() is Board first) return first;
        return ed.CreateBoard("Notizen", open: true);
    }

    void OpenQuickNote(string initial = "")
    {
        if (quickNote != null) { quickNote.Activate(); quickNote.Text.Focus(); return; }
        var boards = new List<Board>();
        void Walk(Guid? parent) { foreach (var b in ed.Data.Children(parent)) { boards.Add(b); Walk(b.Id); } }
        Walk(null);
        quickNote = new QuickNoteWindow(boards, ed.Board?.Id, initial);
        quickNote.Submitted += (text, board) => AddQuickNote(text, board);
        quickNote.Closed += (_, _) => quickNote = null;
        quickNote.Show();
        if (OperatingSystem.IsWindows() && quickNote.TryGetPlatformHandle()?.Handle is IntPtr h) SetForegroundWindow(h);
    }

    /// Schnell-Notiz in „Unsortiert“: ein einzelner Link wird eine Linkkarte, eine Liste eine Aufgabenliste.
    void AddQuickNote(string text, Guid? board = null)
    {
        var target = InboxTarget(board);
        text = text.Replace("\r\n", "\n").Trim();
        if (text.Length == 0) return;
        var r = SmartPaste.Classify(text);
        Card card;
        if (r.Kind == SmartPaste.Kind.Links && r.Links.Count == 1)
        {
            var url = r.Links[0].ToString();
            var (w, h) = CardGeometry.Default(SpotifyLink.Is(url) ? CardKind.Audio : CardKind.Link);
            card = SpotifyLink.Is(url)
                ? new Card { Kind = CardKind.Audio, LinkUrl = url, Artist = "Spotify", W = w, H = h }
                : new Card { Kind = CardKind.Link, LinkUrl = url, W = w, H = h };
        }
        else if (r.Kind == SmartPaste.Kind.Tasks)
        {
            var (w, _) = CardGeometry.Default(CardKind.Tasks);
            card = new Card { Kind = CardKind.Tasks, Items = r.Tasks, W = w, H = TaskLayout.Height(r.Tasks.Count) };
        }
        else
        {
            var (w, h) = CardGeometry.Default(CardKind.Text);
            card = new Card { Kind = CardKind.Text, Text = text, W = w, H = Math.Max(h, NeededHeight(new Card { W = w }, text)) };
        }
        var added = ed.AddToInbox(target, card);
        if (added.Kind == CardKind.Link && ed.Board == target) LoadPreview(added);
        SaveNow();
        if (ed.Board != target) OpenBoard(target);
        inboxButton.IsChecked = true;
        ShowNotice($"In „Unsortiert“ von „{target.Name}“ abgelegt.");
    }

    /// Dateien aus „Senden an“ oder vom Start: kommen nach „Unsortiert“ des aktuellen Boards.
    void ReceiveFiles(IReadOnlyList<string> files)
    {
        var backups = files.Where(f => f.EndsWith("." + Backup.Extension, StringComparison.OrdinalIgnoreCase)).ToList();
        var templates = files.Where(f => f.EndsWith("." + Templates.Extension, StringComparison.OrdinalIgnoreCase)).ToList();
        var rest = files.Except(backups).Except(templates).ToList();
        if (backups.Count > 0) { _ = ImportBackup(backups[0]); return; }
        foreach (var t in templates)
        {
            try { var boards = Templates.Load(t, store.Media); if (boards.Count > 0) ed.AddBoards(boards, $"Vorlage „{Path.GetFileNameWithoutExtension(t)}“"); }
            catch (Exception) { ShowNotice("Diese Vorlage ließ sich nicht lesen."); }
        }
        if (rest.Count == 0) return;
        var target = InboxTarget();
        int ok = 0, skipped = 0;
        foreach (var f in rest)
            if (MakeFileCard(f, 0, 0, inbox: target) != null) ok++; else skipped++;
        if (ok > 0)
        {
            if (ed.Board != target) OpenBoard(target);
            inboxButton.IsChecked = true;
        }
        ShowNotice(skipped == 0 ? $"{ok} {(ok == 1 ? "Datei" : "Dateien")} in „Unsortiert“ abgelegt."
            : $"{ok} abgelegt, {skipped} übersprungen (Pinnwerk nimmt Bilder, Audio und Textdateien).");
    }

    // MARK: Erinnerungen

    /// Fällige Aufgaben mit Erinnerung: solange Pinnwerk läuft, erscheint ein Hinweisfenster.
    async void CheckReminders()
    {
        if (readOnly || opt.SelfTest || dialogOpen) return;
        var due = ed.DueReminders();
        if (due.Count == 0) return;
        ed.MarkReminded(due);
        MarkDirty();
        var list = new StackPanel { Spacing = 6, MaxWidth = 420 };
        foreach (var r in due.Take(8))
        {
            list.Children.Add(new TextBlock { Text = r.Item.Text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(new TextBlock { Text = $"{r.Board.Name} · fällig {TaskList.DueText(r.Item.Due ?? DateTime.Now, DateTime.Now)}", FontSize = 12, Opacity = 0.65, Margin = new Thickness(0, 0, 0, 6) });
        }
        if (due.Count > 8) list.Children.Add(new TextBlock { Text = $"… und {due.Count - 8} weitere", Opacity = 0.65 });
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        var d = new ContentDialog
        {
            Title = due.Count == 1 ? "Erinnerung" : $"{due.Count} Erinnerungen", Content = list,
            PrimaryButtonText = "Zum Board", CloseButtonText = "OK", DefaultButton = ContentDialogButton.Primary,
        };
        if (await Show(d) == ContentDialogResult.Primary)
        {
            OpenBoard(due[0].Board);
            ed.Select(new[] { due[0].Card.Id });
            canvas.Reveal(due[0].Card);
        }
    }

    // MARK: Einstellungen für das Erfassen

    static string SendToLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Pinnwerk.lnk");

    async void ShowCaptureSettings()
    {
        EndEdit();
        var panel = new StackPanel { Spacing = 12, Width = 460 };
        var d = new ContentDialog { Title = "Schnell-Notiz und „Senden an“", Content = panel, CloseButtonText = "Schließen" };
        void Fill()
        {
            panel.Children.Clear();
            var row = new DockPanel();
            var toggle = new ToggleSwitch { IsChecked = ed.Data.Settings.QuickNote, OnContent = "", OffContent = "", MinWidth = 0 };
            toggle.IsCheckedChanged += (_, _) => { ed.Data.Settings.QuickNote = toggle.IsChecked == true; MarkDirty(); UpdateHotkey(); };
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = "Strg+Alt+N überall", FontWeight = FontWeight.SemiBold });
            t.Children.Add(new TextBlock { Text = "Öffnet die Schnell-Notiz auch aus anderen Programmen, solange Pinnwerk läuft. Die Notiz landet in „Unsortiert“.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7 });
            row.Children.Add(t);
            panel.Children.Add(row);

            var exists = OperatingSystem.IsWindows() && File.Exists(SendToLink);
            var s = new StackPanel { Spacing = 6 };
            s.Children.Add(new TextBlock { Text = "Im Menü „Senden an“", FontWeight = FontWeight.SemiBold });
            s.Children.Add(new TextBlock
            {
                Text = "Rechtsklick auf Bilder, Audio oder Textdateien im Explorer → Senden an → Pinnwerk. Die Dateien landen in „Unsortiert“ des offenen Boards.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
            });
            var b = new Button { Content = exists ? "Aus „Senden an“ entfernen" : "Zu „Senden an“ hinzufügen", IsEnabled = OperatingSystem.IsWindows() };
            b.Click += (_, _) => { ToggleSendTo(!exists); Fill(); };
            s.Children.Add(b);
            if (!OperatingSystem.IsWindows()) s.Children.Add(new TextBlock { Text = "Nur unter Windows verfügbar.", FontSize = 12, Opacity = 0.6 });
            panel.Children.Add(s);
        }
        Fill();
        await Show(d);
    }

    void ToggleSendTo(bool add)
    {
        try
        {
            if (!add) { File.Delete(SendToLink); ShowNotice("Pinnwerk ist nicht mehr im Menü „Senden an“."); return; }
            var exe = Environment.ProcessPath ?? "";
            if (exe.Length == 0) return;
            static string Q(string s) => "'" + s.Replace("'", "''") + "'";
            var script = $"$s=(New-Object -ComObject WScript.Shell).CreateShortcut({Q(SendToLink)});$s.TargetPath={Q(exe)};$s.WorkingDirectory={Q(Path.GetDirectoryName(exe) ?? "")};$s.Description='Nach Pinnwerk „Unsortiert“ senden';$s.Save()";
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-Command", script }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            p?.WaitForExit(10_000);
            ShowNotice(File.Exists(SendToLink) ? "Pinnwerk steht jetzt im Menü „Senden an“." : "Der Eintrag ließ sich nicht anlegen.");
        }
        catch (Exception) { ShowNotice("Der Eintrag ließ sich nicht ändern."); }
    }
}
