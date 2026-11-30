using Avalonia;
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
        Expect(emptyHint.IsVisible, "Leeres Board zeigt den Hinweis");
        nav.SelectedItem = AllItems(nav.MenuItems).First(i => (string?)i.Content == see.Name);
        await Tick();
        Expect(ed.Board?.Name == see.Name, "Zurück zum Board");

        // Doppelklick auf leere Fläche -> Textkarte, tippen, Esc
        var count = see.Cards.Count;
        var empty = new Point(canvas.Bounds.Width - 260, canvas.Bounds.Height - 200);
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
        Expect(ed.Board.Cards.Count == before - n, "Entf löscht die Auswahl");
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

        // Speichern und erneut laden (wie nach einem Neustart)
        var expected = Store.Serialize(ed.Data);
        SaveNow();
        var reloaded = new Store(store.Path).Load();
        Expect(Store.Serialize(reloaded) == expected, "Gespeicherte Datei enthält genau den aktuellen Stand");
        Expect(reloaded.Boards.SelectMany(b => b.Cards).Any(c => c.Text == "Hallo Windows"), "Neue Karte ist nach dem Neuladen da");
    }
}
