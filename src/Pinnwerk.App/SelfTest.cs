using Avalonia;
using Avalonia.LogicalTree;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentAvalonia.UI.Controls;
using Pinnwerk.Core;

namespace Pinnwerk.App;

/// Selbsttest: bedient das echte Fenster mit künstlichen Maus- und Tastenereignissen
/// (derselbe Weg wie echte Eingaben) und prüft das Ergebnis. Läuft nur mit PINNWERK_DATA,
/// also nie mit den echten Daten.
sealed partial class MainWindow
{
    readonly Pointer testPointer = new(Pointer.GetNextFreeId(), PointerType.Mouse, true);
    ulong testTime = 1000;
    int pass, fail;

    void Expect(bool ok, string name)
    {
        if (ok) pass++; else fail++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
    }

    static Task Tick(int ms = 60) => Task.Delay(ms);

    Point Root(Point onCanvas) => canvas.TranslatePoint(onCanvas, this) ?? onCanvas;

    void Press(Point p, int clicks = 1, KeyModifiers mods = KeyModifiers.None, bool right = false)
    {
        var props = right
            ? new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed)
            : new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        canvas.RaiseEvent(new PointerPressedEventArgs(canvas, testPointer, this, Root(p), testTime += 10, props, mods, clicks));
    }

    void Move(Point p)
    {
        var props = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
        canvas.RaiseEvent(new PointerEventArgs(PointerMovedEvent, canvas, testPointer, this, Root(p), testTime += 10, props, KeyModifiers.None));
    }

    void Release(Point p)
    {
        var props = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, testPointer, this, Root(p), testTime += 10, props, KeyModifiers.None, MouseButton.Left));
    }

    void Wheel(Point p, double dy, KeyModifiers mods)
    {
        var props = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other);
        canvas.RaiseEvent(new PointerWheelEventArgs(canvas, testPointer, this, Root(p), testTime += 10, props, mods, new Vector(0, dy)));
    }

    void SendKey(Key key, KeyModifiers mods = KeyModifiers.None, Interactive? target = null)
    {
        var t = target ?? (FocusManager?.GetFocusedElement() as Interactive) ?? this;
        t.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, KeyModifiers = mods, Source = t });
        t.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = key, KeyModifiers = mods, Source = t });
    }

    Point ScreenOf(Card c) { var r = canvas.EditorRect(c); return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

    async Task RunSelfTest()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PINNWERK_DATA")))
        {
            Console.WriteLine("FAIL Selbsttest braucht PINNWERK_DATA (Schutz der echten Daten)");
            Environment.ExitCode = 1; Close(); return;
        }
        try { await Steps(); }
        catch (Exception e) { Expect(false, "Ausnahme: " + e); }
        Console.WriteLine($"\n{pass} bestanden, {fail} fehlgeschlagen");
        Environment.ExitCode = fail == 0 ? 0 : 1;
        Program.ExitCode = Environment.ExitCode;
        Close();
    }

    async Task Steps()
    {
        await Tick(400);
        var see = ed.Data.Boards.First(b => b.Name == "Wochenende am See");
        Expect(ed.Board == see, "Zuletzt geöffnetes Board ist offen");
        Expect(AllItems(nav.MenuItems).Count() == ed.Data.Boards.Count, "Navigation zeigt alle Boards (auch Unterboards)");

        // Board wechseln über die Navigation
        var kueche = AllItems(nav.MenuItems).First(i => (string?)i.Content == "Küche");
        nav.SelectedItem = kueche;
        await Tick();
        Expect(ed.Board?.Name == "Küche", "Klick in der Navigation öffnet das Board");
        Expect(!emptyHint.IsVisible, "Board mit Karten zeigt keinen Leer-Hinweis");
        nav.SelectedItem = AllItems(nav.MenuItems).First(i => (string?)i.Content == see.Name);
        await Tick();
        Expect(ed.Board?.Name == see.Name, "Zurück zum Board");

        // Doppelklick auf leere Fläche -> Textkarte, tippen, Esc
        var count = see.Cards.Count;
        // Freie Fläche rechts neben allen Karten anzeigen (das Beispiel-Board ist dicht belegt).
        var (vx, vy) = (ed.Board!.ViewX, ed.Board.ViewY);
        if (ed.Bounds() is { } bb) { ed.Board.ViewX = bb.X + bb.W + 400; ed.Board.ViewY = bb.Y; }
        canvas.InvalidateVisual();
        await Tick();
        var empty = EmptySpot();
        Press(empty); Release(empty);
        Press(empty, clicks: 2); Release(empty);
        await Tick(150);
        Expect(ed.Board!.Cards.Count == count + 1, "Doppelklick legt eine Textkarte an");
        Expect(editor != null && editor.IsFocused, "Textfeld ist offen und hat den Fokus");
        editor!.RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Text = "Hallo Windows" });
        await Tick();
        SendKey(Avalonia.Input.Key.Escape, target: editor);
        await Tick();
        var created = ed.Board.Cards.OrderBy(c => c.Z).Last();
        Expect(editor == null && created.Text == "Hallo Windows", "Getippter Text landet auf der Karte, Esc beendet");
        Expect(ed.UndoName == "Text ändern", "Text ist ein Rückgängig-Schritt");

        // Leere neue Karte verschwindet wieder
        SendKey(Avalonia.Input.Key.N, KeyModifiers.Control, this);
        await Tick(120);
        Expect(editor != null && ed.Board.Cards.Count == count + 2, "Strg+N legt eine Textkarte an");
        SendKey(Avalonia.Input.Key.Escape, target: editor);
        await Tick();
        Expect(ed.Board.Cards.Count == count + 1 && ed.RedoName == null, "Leer gebliebene neue Karte wird verworfen");

        // Ziehen
        var x0 = created.X;
        var from = ScreenOf(created);
        Press(from); Move(from + new Point(10, 5)); Move(from + new Point(80, 40)); Release(from + new Point(80, 40));
        await Tick();
        created = ed.Board.Cards.First(c => c.Id == created.Id);
        Expect(Math.Abs(created.X - (x0 + 80 / ed.Board.Zoom)) < 0.5, "Ziehen verschiebt die Karte");
        Expect(ed.UndoName == "Verschieben", "Verschieben ist ein Rückgängig-Schritt");

        // Rückgängig / Wiederholen über die Tastatur
        canvas.Focus();
        SendKey(Avalonia.Input.Key.Z, KeyModifiers.Control, this);
        await Tick();
        Expect(Math.Abs(ed.Board!.Cards.First(c => c.Id == created.Id).X - x0) < 0.5, "Strg+Z setzt die Position zurück");
        SendKey(Avalonia.Input.Key.Y, KeyModifiers.Control, this);
        await Tick();
        Expect(ed.Board!.Cards.First(c => c.Id == created.Id).X > x0 + 1, "Strg+Y stellt sie wieder her");

        // Größe ändern am Griff
        created = ed.Board.Cards.First(c => c.Id == created.Id);
        ed.Select(new[] { created.Id });
        var r = canvas.EditorRect(created);
        var w0 = created.W;
        var grip = new Point(r.Right + 2, r.Bottom + 2);
        Press(grip); Move(grip + new Point(5, 0)); Move(grip + new Point(60, 30)); Release(grip + new Point(60, 30));
        await Tick();
        Expect(ed.Board.Cards.First(c => c.Id == created.Id).W > w0 + 40, "Griff unten rechts ändert die Größe");
        (ed.Board.ViewX, ed.Board.ViewY) = (vx, vy);
        canvas.InvalidateVisual();
        await Tick();

        // Rahmen aufziehen wählt mehrere Karten
        var a = canvas.EditorRect(ed.Board.Cards[0]);
        var band0 = new Point(a.X - 20, a.Y - 20);
        var band1 = new Point(a.X + 400, a.Y + 30);
        Press(band0); Move(band0 + new Point(5, 5)); Move(band1); Release(band1);
        await Tick();
        Expect(ed.Selection.Count >= 2, $"Rahmen wählt mehrere Karten ({ed.Selection.Count})");

        // Entf löscht, Strg+Z holt zurück
        var before = ed.Board.Cards.Count;
        var n = ed.Selection.Count;
        canvas.Focus();
        SendKey(Avalonia.Input.Key.Delete, target: canvas);
        await Tick();
        Expect(ed.Board.Cards.Count < before && ed.Data.Trash.Count > 0, "Entf legt die Auswahl in den Papierkorb");
        SendKey(Avalonia.Input.Key.Z, KeyModifiers.Control, canvas);
        await Tick();
        Expect(ed.Board!.Cards.Count == before, "Strg+Z holt gelöschte Karten zurück");

        // Strg+D dupliziert
        ed.Select(new[] { ed.Board.Cards[0].Id });
        SendKey(Avalonia.Input.Key.D, KeyModifiers.Control, canvas);
        await Tick();
        Expect(ed.Board.Cards.Count == before + 1, "Strg+D dupliziert");

        // Pfeiltaste verschiebt
        var sel = ed.SelectedCards.First();
        var sx = sel.X;
        SendKey(Avalonia.Input.Key.Right, KeyModifiers.Shift, canvas);
        await Tick();
        Expect(Math.Abs(ed.SelectedCards.First().X - (sx + 10)) < 0.01, "Umschalt+Pfeil verschiebt um 10");

        // Strg+Mausrad zoomt um den Zeiger
        var p = new Point(400, 300);
        var w = Viewport.ToWorld(ed.Board, p.X, p.Y);
        Wheel(p, 2, KeyModifiers.Control);
        await Tick();
        var w2 = Viewport.ToWorld(ed.Board, p.X, p.Y);
        Expect(ed.Board.Zoom > 1.1 && Math.Abs(w.X - w2.X) < 0.01, "Strg+Mausrad zoomt um den Mauszeiger");
        Expect(zoomLabel.Text == $"{Math.Round(ed.Board.Zoom * 100)} %", "Zoomanzeige folgt");
        SendKey(Avalonia.Input.Key.D0, KeyModifiers.Control, canvas);
        await Tick();
        Expect(Math.Abs(ed.Board.Zoom - 1) < 0.001, "Strg+0 setzt auf 100 %");
        Wheel(p, -1, KeyModifiers.None);
        await Tick();
        Expect(ed.Board.ViewY != w.Y - p.Y, "Mausrad verschiebt die Fläche");

        // Details und Farbe
        SendKey(Avalonia.Input.Key.I, KeyModifiers.Control, canvas);
        await Tick();
        Expect(details.IsVisible, "Strg+I öffnet die Details");
        ed.SetColor("sage");
        await Tick();
        Expect(ed.SelectedCards.All(c => c.Kind == CardKind.Note && c.Color == "sage"), "Farbe aus den Details macht eine Notiz");

        // Suche filtert die Navigation
        search.Text = "Erdbeeren";
        await Tick();
        var hits = AllItems(nav.MenuItems).Where(i => i.Tag is Guid).ToList();
        Expect(hits.Count == 1 && hits[0].Tag is Guid g && g == see.Id, "Suche findet Board über Kartentext");
        search.Text = "";
        await Tick();
        Expect(AllItems(nav.MenuItems).Count() == ed.Data.Boards.Count, "Suche leeren zeigt wieder alle Boards");

        // Board anlegen (wie nach dem Dialog), umbenennen und löschen mit Rückgängig
        var nb = ed.CreateBoard("Selbsttest-Board");
        await Tick();
        Expect(AllItems(nav.MenuItems).Any(i => i.Tag is Guid id && id == nb.Id) && ed.Board == nb, "Neues Board erscheint und ist offen");
        ed.DeleteBoard(nb);
        await Tick();
        Expect(ed.Data.Find(nb.Id) == null && ed.Board != null, "Board gelöscht, ein anderes ist offen");
        SendKey(Avalonia.Input.Key.Z, KeyModifiers.Control, canvas);
        await Tick();
        Expect(ed.Data.Find(nb.Id) != null, "Strg+Z holt das Board zurück");

        await NewFeatureSteps();

        // Speichern und erneut laden (wie nach einem Neustart)
        var expected = Store.Serialize(ed.Data);
        SaveNow();
        var reloaded = new Store(store.Path).Load();
        Expect(Store.Serialize(reloaded) == expected, "Gespeicherte Datei enthält genau den aktuellen Stand");
        Expect(reloaded.Boards.SelectMany(b => b.Cards).Any(c => c.Text == "Hallo Windows"), "Neue Karte ist nach dem Neuladen da");
    }

    Card? Find(Func<Card, bool> f) => ed.Board?.Cards.FirstOrDefault(f);

    /// Eine Stelle auf der Fläche ohne Karte, abseits von Werkzeugleiste und Zoom (mit Platz für eine neue Karte).
    Point EmptySpot()
    {
        for (var y = 160.0; y < canvas.Bounds.Height - 160; y += 20)
            for (var x = canvas.Bounds.Width - 300; x > 200; x -= 20)
            {
                var ok = true;
                for (var dx = -130.0; dx <= 130 && ok; dx += 20)
                    for (var dy = -60.0; dy <= 60 && ok; dy += 20)
                    {
                        var w = canvas.WorldAt(new Point(x + dx, y + dy));
                        if (ed.HitTest(w.X, w.Y, ed.Board!.Zoom) != null) ok = false;
                    }
                if (ok) return new Point(x, y);
            }
        return new Point(canvas.Bounds.Width - 260, canvas.Bounds.Height - 200);
    }

    async Task NewFeatureSteps()
    {
        var see = ed.Data.Boards.First(b => b.Name == "Wochenende am See");
        if (ed.Board != see) { OpenBoard(see); await Tick(); }
        canvas.ZoomReset();
        canvas.Focus();

        // Leeres Board zeigt den Hinweis
        var empty = ed.CreateBoard("Leer");
        await Tick();
        Expect(emptyHint.IsVisible, "Leeres Board zeigt den Hinweis");
        OpenBoard(see);
        await Tick();

        // Stift: zeichnen, radieren
        SendKey(Avalonia.Input.Key.P, target: canvas);
        await Tick();
        Expect(canvas.Tool == Tool.Pen && penBar.IsVisible, "P wählt den Stift, die Stiftleiste erscheint");
        SendKey(Avalonia.Input.Key.D2, target: canvas);
        await Tick();
        Expect(canvas.PenName == "marker", "2 wählt den Marker");
        var strokesBefore = ed.Board!.Cards.Where(c => c.Kind == CardKind.Stroke).Select(c => c.Id).ToHashSet();
        var s0 = new Point(300, 300);
        Press(s0); Move(s0 + new Point(20, 10)); Move(s0 + new Point(60, 30)); Move(s0 + new Point(120, 20)); Release(s0 + new Point(120, 20));
        await Tick();
        var stroke = Find(c => c.Kind == CardKind.Stroke && !strokesBefore.Contains(c.Id));
        Expect(stroke != null && stroke.Pen == "marker", "Ziehen mit dem Stift legt einen Strich an");
        SendKey(Avalonia.Input.Key.D4, target: canvas);
        await Tick();
        Expect(canvas.Tool == Tool.Eraser, "4 wählt den Radierer");
        var mid = s0 + new Point(60, 30);
        Press(mid + new Point(-8, 0)); Move(mid); Move(mid + new Point(8, 0)); Release(mid + new Point(8, 0));
        await Tick();
        Expect(stroke != null && ed.Board!.Card(stroke.Id) == null && strokesBefore.All(id => ed.Board.Card(id) != null), "Radierer entfernt nur den überfahrenen Strich");
        SendKey(Avalonia.Input.Key.Escape, target: canvas);
        await Tick();
        Expect(canvas.Tool == Tool.Select && !penBar.IsVisible, "Esc beendet das Zeichnen");

        // Pfeil von Karte zu Karte
        var a = ed.AddCard(CardKind.Note, 200, 500, "sand", c => c.Text = "A")!;
        var b = ed.AddCard(CardKind.Note, 600, 500, "sky", c => c.Text = "B")!;
        await Tick();
        SendKey(Avalonia.Input.Key.A, target: canvas);
        var pa = ScreenOf(a); var pb = ScreenOf(b);
        Press(pa); Move(pa + new Point(30, 0)); Move(pb); Release(pb);
        await Tick();
        Expect(Find(c => c.IsArrow && c.FromCard == a.Id && c.ToCard == b.Id) != null, "Pfeil-Werkzeug verbindet zwei Karten");

        // Mindmap: Tab auf ausgewählter Karte legt eine Kind-Karte samt Pfeil an
        canvas.Tool = Tool.Select;
        ed.Select(new[] { b.Id });
        canvas.Focus();
        SendKey(Avalonia.Input.Key.Tab, target: canvas);
        await Tick(120);
        var child = EditingCard;
        Expect(child != null && Find(c => c.IsArrow && c.FromCard == b.Id && c.ToCard == child.Id) != null, "Tab legt eine Kind-Karte mit Pfeil an und öffnet sie");
        editor!.RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Text = "Kind" });
        SendKey(Avalonia.Input.Key.Enter, target: editor);
        await Tick(120);
        var sib = EditingCard;
        Expect(sib != null && sib.Id != child!.Id && ed.MindmapParent(sib.Id) == b.Id, "Enter in der Mindmap legt eine Geschwister-Karte an");
        Expect(ed.Board!.Card(child!.Id)?.Text == "Kind", "Text der ersten Kind-Karte bleibt erhalten");
        SendKey(Avalonia.Input.Key.Escape, target: editor);
        await Tick();
        Expect(ed.Board.Card(sib!.Id) != null, "Leere Mindmap-Karte bleibt stehen (sie hängt am Pfeil)");

        // Aufgabenliste schreiben und abhaken
        SendKey(Avalonia.Input.Key.L, KeyModifiers.Control | KeyModifiers.Shift, canvas);
        await Tick(120);
        var tasks = EditingCard;
        Expect(tasks?.Kind == CardKind.Tasks, "Strg+Umschalt+L legt eine Aufgabenliste an");
        editor!.RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Text = "Brot" });
        SendKey(Avalonia.Input.Key.Enter, target: editor);
        editor!.RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Text = "Milch" });
        SendKey(Avalonia.Input.Key.Escape, target: editor);
        await Tick();
        tasks = ed.Board.Card(tasks!.Id);
        Expect(tasks?.Items is { Count: 2 } items && items[0].Text == "Brot" && items[1].Text == "Milch", "Jede Zeile wird eine Aufgabe");
        ed.ClearSelection();
        var box = TaskLayout.CheckRect(tasks!, 1);
        var boxScreen = canvas.EditorRect(new Card { X = box.X, Y = box.Y, W = box.W, H = box.H });
        var bp = new Point(boxScreen.X + boxScreen.Width / 2, boxScreen.Y + boxScreen.Height / 2);
        Press(bp); Release(bp);
        await Tick();
        Expect(ed.Board.Card(tasks!.Id)?.Items?[1].Done == true, "Klick auf den Kreis hakt die Aufgabe ab");

        // Spalte: Karte hineinziehen
        var col = ed.AddCard(CardKind.Column, 1000, 300, setup: c => c.Text = "Ideen")!;
        var loose = ed.AddCard(CardKind.Text, 1000, 700, setup: c => c.Text = "Lose")!;
        await Tick();
        var lp = ScreenOf(loose);
        var cp = canvas.EditorRect(col);
        var target = new Point(cp.X + cp.Width / 2, cp.Y + cp.Height - 10);
        Press(lp); Move(lp + new Point(0, -10)); Move(target); Release(target);
        await Tick();
        Expect(ed.Board.Card(loose.Id)?.ColumnId == col.Id, "Karte in eine Spalte ziehen legt sie hinein");

        // „Unsortiert“: Strg+E legt hinein, Panel zeigt sie, „Auf die Fläche legen“ holt sie zurück
        ed.Select(new[] { a.Id });
        SendKey(Avalonia.Input.Key.E, KeyModifiers.Control, canvas);
        await Tick();
        Expect(ed.Board.Card(a.Id)?.InInbox == true && !ed.Board.OnCanvas.Contains(ed.Board.Card(a.Id)!), "Strg+E legt die Karte nach „Unsortiert“");
        Expect(Find(c => c.IsArrow && c.FromCard == a.Id) == null || !ed.Board.OnCanvas.Any(c => c.IsArrow && c.FromCard == a.Id), "Pfeile zu Karten in „Unsortiert“ sind nicht auf der Fläche");
        SendKey(Avalonia.Input.Key.U, KeyModifiers.Control | KeyModifiers.Shift, canvas);
        await Tick();
        Expect(inboxPanel.IsVisible && inboxList.Children.Count == ed.Board.Inbox.Count(), "Strg+Umschalt+U zeigt „Unsortiert“ mit allen Karten");
        Expect(inboxCount.Text == ed.Board.Inbox.Count().ToString(), "Zähler an der Schaltfläche stimmt");
        var placeButton = inboxList.GetLogicalDescendants().OfType<Button>().First(x => x.Content as string == "Auf die Fläche legen");
        var firstInbox = ed.Board.Inbox.First();
        placeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Tick();
        Expect(ed.Board.Card(firstInbox.Id)?.InInbox == false, "„Auf die Fläche legen“ holt die Karte auf die Fläche");

        // Schnell-Notiz: Link landet als Linkkarte in „Unsortiert“
        var inboxBefore = ed.Board.Inbox.Count();
        AddQuickNote("https://example.com/artikel");
        await Tick();
        Expect(ed.Board.Inbox.Count() == inboxBefore + 1 && ed.Board.Inbox.Last().Kind == CardKind.Link, "Schnell-Notiz mit Link wird eine Linkkarte in „Unsortiert“");

        // Übergabe einer zweiten Instanz („Senden an“, --note)
        Incoming.Write(store.Folder, new Incoming.Request("Von der zweiten Instanz", new List<string>(), true));
        ProcessIncoming();
        await Tick();
        Expect(ed.Board.Inbox.Any(c => c.Text == "Von der zweiten Instanz"), "Notiz einer zweiten Instanz kommt in „Unsortiert“ an");
        Expect(!Directory.EnumerateFiles(Incoming.Folder(store.Folder), "*.json").Any(), "Übergabedatei wird danach entfernt");

        // Einfügen mit Verstand
        ed.ClearSelection();
        PasteText("Was\tBetrag\nZelt\t120\nKocher\t45", 400, 900, smart: true);
        await Tick();
        Expect(ed.Board.Cards.OrderBy(c => c.Z).Last().Kind == CardKind.Table, "Eingefügte Tabelle wird eine Tabellenkarte");
        PasteText("- Sonnencreme\n- Badetuch\n- Buch", 700, 900, smart: true);
        await Tick();
        Expect(ed.Board.Cards.OrderBy(c => c.Z).Last() is { Kind: CardKind.Tasks, Items.Count: 3 }, "Eingefügte Liste wird eine Aufgabenliste");
        PasteText("- Sonnencreme\n- Badetuch", 900, 900, smart: false);
        await Tick();
        Expect(ed.Board.Cards.OrderBy(c => c.Z).Last().Kind == CardKind.Text, "Strg+Umschalt+V setzt nur Text ein");

        // Kopieren und Einsetzen innerhalb von Pinnwerk
        ed.Select(new[] { b.Id });
        clipboardCards = ed.CopySelection();
        var cnt = ed.Board.Cards.Count;
        ed.Paste(clipboardCards, 300, 1200);
        await Tick();
        Expect(ed.Board.Cards.Count == cnt + 1, "Kopierte Karte lässt sich einsetzen");

        // Unterboard-Karte: Doppelklick öffnet das Board
        var sub = ed.AddSubBoard("Selbsttest-Unterboard", 300, 1500)!;
        await Tick();
        var sp = ScreenOf(sub);
        canvas.Reveal(sub);
        await Tick();
        sp = ScreenOf(ed.Board.Card(sub.Id)!);
        Press(sp); Release(sp);
        Press(sp, clicks: 2); Release(sp);
        await Tick();
        Expect(ed.Board?.Name == "Selbsttest-Unterboard", "Doppelklick auf eine Unterboard-Karte öffnet das Board");
        Expect(AllItems(nav.MenuItems).Any(i => i.Tag is Guid id && id == ed.Board!.Id), "Unterboard steht in der Navigation");
        OpenBoard(see);
        await Tick();

        // Papierkorb: Board löschen und zurückholen
        var subBoard = ed.Data.Boards.First(x => x.Name == "Selbsttest-Unterboard");
        ed.DeleteBoard(subBoard);
        await Tick();
        var entry = ed.Data.Trash.FirstOrDefault(t => t.Kind == "board" && t.Title == "Selbsttest-Unterboard");
        Expect(entry != null && ed.Board!.Card(sub.Id) == null, "Gelöschtes Board liegt im Papierkorb, seine Karte ist weg");
        Expect(AllItems(nav.FooterMenuItems).Any(i => (i.Content as string ?? "").StartsWith("Papierkorb (")), "Papierkorb zeigt die Anzahl");
        ed.RestoreTrash(entry!);
        await Tick();
        Expect(ed.Data.Boards.Any(x => x.Name == "Selbsttest-Unterboard") && ed.Data.Find(see.Id)!.Cards.Any(c => c.TargetBoardId == subBoard.Id && c.Kind == CardKind.Board), "Zurückholen bringt Board und Karte wieder");

        // Vorlage
        var boardsBefore = ed.Data.Boards.Count;
        ed.AddBoards(new List<Board> { Templates.Create("travel", DateTime.Now) }, "Vorlage");
        await Tick();
        Expect(ed.Data.Boards.Count == boardsBefore + 1 && ed.Board!.Cards.Count >= 3, "Vorlage legt ein gefülltes Board an und öffnet es");
        OpenBoard(see);
        ed.DeleteBoard(empty);
        await Tick();

        // Werkzeugleiste: keine abgeschalteten Knöpfe mehr
        Expect(rail.GetLogicalDescendants().OfType<Button>().All(x => x.IsEnabled), "Alle Werkzeuge links sind benutzbar");
    }
}
