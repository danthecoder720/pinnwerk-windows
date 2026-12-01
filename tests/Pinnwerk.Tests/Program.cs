using System.Text.Json;
using Pinnwerk.Core;

// Kleiner Testläufer ohne fremde Bibliothek. Jeder Test arbeitet in einem eigenen Temp-Ordner,
// nie mit echten Daten. Ausgabe: PASS/FAIL pro Test, Exit-Code 1 bei einem Fehler.

var root = Path.Combine(Path.GetTempPath(), "pinnwerk-tests-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(root);
// Sicherheitsnetz: selbst wenn ein Test DefaultPath() benutzt, landet er im Temp-Ordner.
Environment.SetEnvironmentVariable("PINNWERK_DATA", Path.Combine(root, "default", "pinnwerk.json"));

int passed = 0, failed = 0;
void Test(string name, Action<string> body)
{
    var dir = Path.Combine(root, (passed + failed).ToString("D2"));
    Directory.CreateDirectory(dir);
    try { body(dir); passed++; Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
}
void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
void Near(double a, double b, string what) { if (Math.Abs(a - b) > 1e-6) throw new Exception($"{what}: {a} statt {b}"); }

PinnwerkData Sample()
{
    var d = new PinnwerkData();
    var b = new Board { Name = "Test" };
    b.Cards.Add(new Card { Text = "Hallo", X = 10, Y = 20, Z = 0 });
    b.Cards.Add(new Card { Kind = CardKind.Note, Color = "sky", Text = "Notiz", X = 300, Y = 20, Z = 1 });
    d.Boards.Add(b);
    return d;
}

// MARK: Speichern

Test("Speichern und Laden behält alles", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var d = SeedData.Create();
    store.Save(d);
    var back = store.Load();
    Check(Store.Serialize(back) == Store.Serialize(d), "Daten nach dem Laden anders");
    Check(store.LoadNotice is null, "unerwarteter Hinweis");
});

Test("Zweites Speichern legt eine Sicherung (.bak) der vorigen Fassung an", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var d = Sample();
    store.Save(d);
    d.Boards[0].Name = "Neu";
    store.Save(d);
    Check(File.Exists(store.BackupPath), "keine .bak");
    var bak = Store.Deserialize(File.ReadAllText(store.BackupPath));
    Check(bak.Boards[0].Name == "Test", "Sicherung hat nicht die vorige Fassung");
    Check(!File.Exists(store.Path + ".tmp"), "Zwischendatei liegengeblieben");
});

Test("Beschädigte Datei: Sicherung wird geladen, kaputte Datei bleibt erhalten", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var d = Sample();
    store.Save(d);
    d.Boards[0].Name = "Zweite";
    store.Save(d);                      // .bak = "Test"
    File.WriteAllText(store.Path, "{ kaputt");
    var back = store.Load();
    Check(back.Boards.Count == 1 && back.Boards[0].Name == "Test", "Sicherung nicht geladen");
    Check(store.LoadNotice is not null, "kein Hinweis");
    var broken = Directory.GetFiles(dir, "p.json.kaputt-*");
    Check(broken.Length == 1 && File.ReadAllText(broken[0]) == "{ kaputt", "kaputte Datei nicht aufbewahrt");
});

Test("Beschädigte Datei ohne Sicherung: leer starten, kaputte Datei bleibt", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    File.WriteAllText(store.Path, "nicht json");
    var back = store.Load();
    Check(back.Boards.Count == 0, "sollte leer sein");
    Check(Directory.GetFiles(dir, "p.json.kaputt-*").Length == 1, "kaputte Datei fehlt");
});

Test("Fehlende Datei, aber Sicherung vorhanden: Sicherung wird geladen", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    store.Save(Sample());
    store.Save(Sample());
    File.Delete(store.Path);
    var back = store.Load();
    Check(back.Boards.Count == 1, "Sicherung nicht geladen");
});

Test("Ältere Datei ohne neue Felder lädt mit Standardwerten", dir =>
{
    var path = Path.Combine(dir, "p.json");
    File.WriteAllText(path, """{"version":1,"boards":[{"id":"6f1c0a52-2a5e-4c7e-9a43-0d1f1e2b3c4d","name":"Alt","cards":[{"text":"x","w":10,"h":5}]}]}""");
    var back = new Store(path).Load();
    var b = back.Boards[0];
    Check(b.Name == "Alt" && b.Zoom == 1 && b.Color == "blue", "Standardwerte fehlen");
    Check(b.Cards[0].W >= 40 && b.Cards[0].H >= 30 && b.Cards[0].Color == "", "Karte nicht repariert");
});

Test("Unbekannte Felder aus einer neueren Fassung bleiben beim Speichern erhalten", dir =>
{
    var path = Path.Combine(dir, "p.json");
    File.WriteAllText(path, """{"version":1,"zukunft":{"a":1},"boards":[{"name":"B","rahmen":"gold","cards":[{"text":"x","stift":[1,2,3]}]}]}""");
    var store = new Store(path);
    var d = store.Load();
    d.Boards[0].Name = "Geändert";
    store.Save(d);
    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    var r = doc.RootElement;
    Check(r.GetProperty("zukunft").GetProperty("a").GetInt32() == 1, "Feld auf oberster Ebene verloren");
    var b = r.GetProperty("boards")[0];
    Check(b.GetProperty("rahmen").GetString() == "gold", "Board-Feld verloren");
    Check(b.GetProperty("cards")[0].GetProperty("stift").GetArrayLength() == 3, "Karten-Feld verloren");
    Check(b.GetProperty("name").GetString() == "Geändert", "Änderung fehlt");
});

Test("Standardpfad folgt PINNWERK_DATA (Tests landen nie in den echten Daten)", dir =>
{
    Check(Store.DefaultPath().StartsWith(root), "PINNWERK_DATA wird nicht beachtet");
});

// MARK: Bearbeiten und Rückgängig

Test("Karte anlegen, rückgängig, wiederholen", dir =>
{
    var ed = new BoardEditor(Sample());
    var c = ed.AddCard(CardKind.Note, 500, 500)!;
    Check(ed.Board!.Cards.Count == 3 && ed.Selection.Contains(c.Id), "Karte nicht angelegt/ausgewählt");
    Check(c.Color == "sand", "Notiz ohne Standardfarbe");
    Check(ed.Undo() && ed.Board!.Cards.Count == 2, "Rückgängig ging nicht");
    Check(ed.Redo() && ed.Board!.Cards.Count == 3, "Wiederholen ging nicht");
    Check(ed.UndoName == "Neue Notiz", "Name der Aktion fehlt");
});

Test("Neue Karte landet nicht genau auf einer anderen", dir =>
{
    var ed = new BoardEditor(Sample());
    var a = ed.AddCard(CardKind.Text, 400, 400)!;
    var b = ed.AddCard(CardKind.Text, 400, 400)!;
    Check(a.X != b.X || a.Y != b.Y, "liegen übereinander");
});

Test("Verschieben lässt fixierte Karten stehen", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.SelectAll();
    ed.Board!.Cards[1].Locked = true;
    ed.MoveSelection(5, 7);
    Near(ed.Board.Cards[0].X, 15, "freie Karte X");
    Near(ed.Board.Cards[1].X, 300, "fixierte Karte bewegt");
});

Test("Duplizieren: neue Ids, versetzt, Kopie ausgewählt", dir =>
{
    var ed = new BoardEditor(Sample());
    var orig = ed.Board!.Cards[0];
    ed.Select(new[] { orig.Id });
    ed.Duplicate();
    Check(ed.Board.Cards.Count == 3, "keine Kopie");
    var copy = ed.Board.Cards[2];
    Check(copy.Id != orig.Id && copy.Text == orig.Text, "Kopie falsch");
    Near(copy.X, orig.X + 24, "Versatz");
    Check(ed.Selection.Single() == copy.Id, "Kopie nicht ausgewählt");
});

Test("Löschen und rückgängig holt die Karten zurück", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.SelectAll();
    ed.Delete();
    Check(ed.Board!.Cards.Count == 0, "nicht gelöscht");
    ed.Undo();
    Check(ed.Board!.Cards.Count == 2 && ed.Selection.Count == 2, "nicht zurück");
});

Test("Farbe entfernen macht aus der Notiz eine Textkarte", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.Select(new[] { ed.Board!.Cards[1].Id });
    ed.SetColor("");
    Check(ed.Board.Cards[1].Kind == CardKind.Text, "noch Notiz");
    ed.SetColor("rose");
    Check(ed.Board.Cards[1].Kind == CardKind.Note && ed.Board.Cards[1].Color == "rose", "keine Notiz");
});

Test("Text ändern ist rückgängig machbar, gleicher Text legt keinen Schritt an", dir =>
{
    var ed = new BoardEditor(Sample());
    var c = ed.Board!.Cards[0];
    ed.SetText(c, "Hallo");
    Check(ed.UndoName is null, "Schritt ohne Änderung");
    ed.SetText(c, "Neu");
    ed.Undo();
    Check(ed.Board!.Cards[0].Text == "Hallo", "Text nicht zurück");
});

Test("Rückgängig lässt den Ausschnitt (Scrollen, Zoom) stehen", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.AddCard(CardKind.Text, 0, 0);
    ed.Board!.ViewX = 999; ed.Board.Zoom = 2;
    ed.Undo();
    Near(ed.Board!.ViewX, 999, "ViewX");
    Near(ed.Board.Zoom, 2, "Zoom");
});

Test("Board löschen nimmt Unterboards mit, rückgängig holt alle zurück", dir =>
{
    var d = SeedData.Create();
    var ed = new BoardEditor(d);
    var reise = d.Boards.First(b => b.Name == "Reiseideen");
    var count = d.Boards.Count;
    ed.DeleteBoard(reise);
    Check(ed.Data.Boards.Count == count - 3, "Unterboards nicht mitgelöscht");
    Check(ed.Data.Boards.All(b => b.Name != "Bergen"), "Bergen noch da");
    ed.Undo();
    Check(ed.Data.Boards.Count == count, "nicht alle zurück");
});

Test("Aktuelles Board löschen öffnet ein anderes", dir =>
{
    var ed = new BoardEditor(SeedData.Create());
    var current = ed.Board!;
    ed.DeleteBoard(current);
    Check(ed.Board is not null && ed.Board.Id != current.Id, "kein anderes Board offen");
});

Test("Board anlegen und umbenennen", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    Check(ed.Board is null, "sollte leer sein");
    var b = ed.CreateBoard("Erstes");
    Check(ed.Board == b && ed.Data.LastBoardId == b.Id, "nicht geöffnet");
    ed.RenameBoard(b, "  Zweites  ");
    Check(ed.Board!.Name == "Zweites", "nicht umbenannt");
    ed.RenameBoard(ed.Board, "   ");
    Check(ed.Board!.Name == "Zweites", "leerer Name angenommen");
});

Test("Rückgängig-Liste ist begrenzt und behält die neuesten Schritte", dir =>
{
    var ed = new BoardEditor(Sample());
    for (int i = 0; i < 230; i++) ed.SetText(ed.Board!.Cards[0], "t" + i);
    int n = 0;
    while (ed.Undo()) n++;
    Check(n == 200, $"{n} Schritte statt 200");
    Check(ed.Board!.Cards[0].Text == "t29", $"ältester Stand {ed.Board.Cards[0].Text}");
});

Test("Klick trifft die oberste Karte", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.Board!.Cards.Add(new Card { X = 0, Y = 0, W = 400, H = 400, Z = 5, Text = "oben" });
    Check(ed.HitTest(50, 50)!.Text == "oben", "falsche Karte");
    Check(ed.HitTest(-50, -50) is null, "Treffer ins Leere");
});

// MARK: Ausschnitt

Test("Zoomen um den Mauszeiger hält den Punkt fest", dir =>
{
    var b = new Board { ViewX = 100, ViewY = 50, Zoom = 1 };
    var before = Viewport.ToWorld(b, 300, 200);
    Viewport.ZoomAt(b, 2, 300, 200);
    var after = Viewport.ToWorld(b, 300, 200);
    Near(after.X, before.X, "X"); Near(after.Y, before.Y, "Y");
    Viewport.ZoomAt(b, 99, 0, 0);
    Near(b.Zoom, Viewport.MaxZoom, "Höchstzoom");
});

Test("Zoomstufen und „Alles zeigen“", dir =>
{
    Near(Viewport.NextStep(1, 1), 1.25, "nach oben");
    Near(Viewport.NextStep(1, -1), 0.75, "nach unten");
    Near(Viewport.NextStep(4, 1), 4, "oben am Ende");
    var b = new Board();
    Viewport.Fit(b, (0, 0, 2000, 1000), 1000, 600);
    Check(b.Zoom < 1, "sollte verkleinern");
    var (sx, sy) = Viewport.ToScreen(b, 1000, 500);
    Near(sx, 500, "Mitte X"); Near(sy, 300, "Mitte Y");
    Viewport.Fit(b, (0, 0, 100, 100), 1000, 600);
    Near(b.Zoom, 1, "kleine Inhalte nicht über 100 %");
});

// MARK: Datenmodell 2

Test("Datei aus W1 (Version 1) lädt ohne Verlust und bekommt Board-Karten für Unterboards", dir =>
{
    var path = Path.Combine(dir, "p.json");
    var parent = Guid.NewGuid(); var child = Guid.NewGuid();
    File.WriteAllText(path, $$"""
    {"version":1,"boards":[{"id":"{{parent}}","name":"Oben","cards":[{"id":"{{Guid.NewGuid()}}","kind":"note","x":5,"y":6,"w":180,"h":100,"text":"Alt","color":"sky","z":0}]},
    {"id":"{{child}}","name":"Unten","parentId":"{{parent}}","cards":[]}]}
    """);
    var d = new Store(path).Load();
    Check(d.Version == PinnwerkData.CurrentVersion, "Version nicht angehoben");
    var top = d.Find(parent)!;
    Check(top.Cards.Any(c => c.Kind == CardKind.Note && c.Text == "Alt" && c.Color == "sky"), "Notiz verloren");
    Check(top.Cards.Count(c => c.Kind == CardKind.Board && c.TargetBoardId == child) == 1, "keine Board-Karte");
    var again = Store.Deserialize(Store.Serialize(d));
    Store.Migrate(again, DateTime.UtcNow);
    Check(again.Find(parent)!.Cards.Count(c => c.Kind == CardKind.Board) == 1, "Board-Karte doppelt");
});

Test("Unbekannte Kartenart aus einer neueren Fassung bleibt erhalten", dir =>
{
    var d = Sample();
    d.Boards[0].Cards[0].KindName = "video";
    var back = Store.Deserialize(Store.Serialize(d));
    Check(back.Boards[0].Cards[0].KindName == "video", "Art verloren");
    Check(back.Boards[0].Cards[0].Kind == CardKind.Text, "wird nicht als Text gezeigt");
});

Test("Alle Kartenarten gehen durch Speichern und Laden", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var d = SeedData.Create(new DateTime(2026, 12, 1));
    store.Save(d);
    var back = store.Load();
    var kinds = back.Boards.SelectMany(b => b.Cards).Select(c => c.Kind).Distinct().ToHashSet();
    foreach (var k in new[] { CardKind.Tasks, CardKind.Table, CardKind.Timeline, CardKind.Kanban, CardKind.Swatch, CardKind.Shape, CardKind.Frame, CardKind.Column, CardKind.Arrow, CardKind.Stroke, CardKind.Board, CardKind.Link, CardKind.Audio, CardKind.Sticker })
        Check(kinds.Contains(k), $"{k} fehlt");
    Check(Store.Serialize(back) == Store.Serialize(d), "Daten anders");
    Check(back.Boards.Any(b => b.Inbox.Count() == 2), "Unsortiert verloren");
});

Test("Pfeile ohne Karten verschwinden beim Laden, Spalten-Verweise ins Leere werden gelöst", dir =>
{
    var d = Sample();
    var b = d.Boards[0];
    b.Cards.Add(new Card { Kind = CardKind.Arrow, FromCard = b.Cards[0].Id, ToCard = Guid.NewGuid() });
    b.Cards[1].ColumnId = Guid.NewGuid();
    Store.Migrate(d, DateTime.UtcNow);
    Check(!b.Cards.Any(c => c.IsArrow), "Pfeil geblieben");
    Check(b.Cards[1].ColumnId is null, "Spalte geblieben");
});

// MARK: Papierkorb

Test("Löschen legt in den Papierkorb, Zurücklegen holt Karten samt Pfeil zurück", dir =>
{
    var d = Sample();
    var ed = new BoardEditor(d);
    var a = d.Boards[0].Cards[0]; var b = d.Boards[0].Cards[1];
    ed.AddArrow(a.Id, b.Id);
    ed.Select(new[] { a.Id });
    ed.Delete();
    Check(d.Trash.Count == 1 && d.Trash[0].CardCount == 1, "kein Eintrag");
    Check(d.Trash[0].Title == "Hallo", $"Titel {d.Trash[0].Title}");
    Check(!d.Boards[0].Cards.Any(c => c.IsArrow), "Pfeil geblieben");
    ed.RestoreTrash(d.Trash[0]);
    Check(ed.Data.Trash.Count == 0, "Eintrag geblieben");
    Check(ed.Board!.Cards.Any(c => c.Id == a.Id) && ed.Board.Cards.Any(c => c.IsArrow), "nicht zurück");
});

Test("Rückgängig nach Löschen entfernt den Papierkorb-Eintrag; endgültig Gelöschtes bleibt weg", dir =>
{
    var ed = new BoardEditor(Sample());
    ed.SelectAll(); ed.Delete();
    Check(ed.Data.Trash.Count == 1, "kein Eintrag");
    ed.Undo();
    Check(ed.Data.Trash.Count == 0 && ed.Board!.Cards.Count == 2, "Rückgängig unvollständig");
    ed.Redo();
    var item = ed.Data.Trash[0];
    ed.ClearSelection();
    ed.AddCard(CardKind.Text, 0, 0);
    ed.DeleteTrashForever(item);
    ed.Undo();
    Check(ed.Data.Trash.Count == 0, "endgültig Gelöschtes kam zurück");
});

Test("Board löschen legt es samt Unterboards in den Papierkorb und entfernt seine Board-Karte", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    var top = ed.CreateBoard("Oben");
    var sub = ed.CreateBoard("Unten", top.Id);
    ed.CreateBoard("Ganz unten", sub.Id);
    Check(ed.Data.Find(top.Id)!.Cards.Count(c => c.Kind == CardKind.Board) == 1, "keine Board-Karte");
    ed.DeleteBoard(ed.Data.Find(sub.Id)!);
    Check(ed.Data.Boards.Count == 1 && ed.Data.Trash[0].Boards.Count == 2, "nicht im Papierkorb");
    Check(ed.Data.Find(top.Id)!.Cards.Count == 0, "Board-Karte geblieben");
    ed.RestoreTrash(ed.Data.Trash[0]);
    Check(ed.Data.Boards.Count == 3 && ed.Data.Find(top.Id)!.Cards.Count(c => c.Kind == CardKind.Board) == 1, "nicht zurückgelegt");
});

Test("Board-Karte löschen nimmt das Unterboard mit in den Papierkorb", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    var top = ed.CreateBoard("Oben");
    var card = ed.AddSubBoard("Unten", 100, 100)!;
    Check(ed.Data.Boards.Count == 2 && ed.Board == top, "Unterboard fehlt oder wurde geöffnet");
    ed.Select(new[] { card.Id });
    ed.Delete();
    Check(ed.Data.Boards.Count == 1 && ed.Data.Trash[0].Boards.Count == 1, "Unterboard nicht im Papierkorb");
    ed.RestoreTrash(ed.Data.Trash[0]);
    Check(ed.Data.Boards.Count == 2 && ed.Data.Boards[1].ParentId == top.Id, "Unterboard nicht zurück");
});

Test("Papierkorb räumt Einträge nach 30 Tagen auf", dir =>
{
    var d = Sample();
    d.Trash.Add(new TrashItem { DeletedAt = DateTime.UtcNow.AddDays(-31) });
    d.Trash.Add(new TrashItem { DeletedAt = DateTime.UtcNow.AddDays(-2) });
    Trash.Purge(d, DateTime.UtcNow);
    Check(d.Trash.Count == 1, "falsch aufgeräumt");
});

// MARK: Sicherung

Test("Sicherung schreiben und wiederherstellen, mit Bildern", dir =>
{
    var store = new Store(Path.Combine(dir, "a", "p.json"));
    var d = Sample();
    var img = store.Media.Import(new byte[] { 1, 2, 3 }, ".png");
    d.Boards[0].Cards.Add(new Card { Kind = CardKind.Image, ImageFile = img });
    var file = Path.Combine(dir, "s.pinnwerk-backup");
    Backup.Write(d, store.Media, file);
    var other = new Store(Path.Combine(dir, "b", "p.json"));
    var back = Backup.Read(file, other.Media, DateTime.UtcNow);
    Check(back.Boards[0].Cards.Count == 3, "Karten fehlen");
    Check(other.Media.Exists(img) && File.ReadAllBytes(other.Media.PathOf(img)).Length == 3, "Bild fehlt");
});

Test("Automatische Sicherung: einmal am Tag, räumt nur eigene alte Dateien auf", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var folder = Path.Combine(dir, "Sicherungen");
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, "fremd.txt"), "x");
    for (int i = 1; i <= 15; i++) File.WriteAllText(Path.Combine(folder, AutoBackup.FileName(new DateTime(2026, 10, i))), "alt");
    var removed = new List<string>();
    var day = new DateTime(2026, 12, 1, 10, 0, 0);
    var (r, _) = AutoBackup.Run(Sample(), store.Media, folder, day, false, p => { removed.Add(p); File.Delete(p); });
    Check(r == AutoBackup.Outcome.Written, $"Ergebnis {r}");
    Check(AutoBackup.Run(Sample(), store.Media, folder, day, false, _ => { }).Result == AutoBackup.Outcome.NotDue, "zweimal am Tag");
    Check(File.Exists(Path.Combine(folder, "fremd.txt")), "fremde Datei gelöscht");
    Check(removed.Count == 2 && Directory.GetFiles(folder, "*.pinnwerk-backup").Length == 14, $"falsch aufgeräumt: {removed.Count}");
    Check(AutoBackup.Run(Sample(), store.Media, Path.Combine(dir, "fehlt", "x"), day, false, _ => { }).Result == AutoBackup.Outcome.FolderMissing, "Ordner ohne Eltern angelegt");
    Check(AutoBackup.Day("Automatische Sicherung 2026-02-30.pinnwerk-backup") is null, "ungültiges Datum");
});

// MARK: Vorlagen

Test("Jede Vorlage enthält ihre Karten; Zeitstrahl liegt in der Zukunft, Tabelle rechnet", dir =>
{
    var now = new DateTime(2026, 12, 1);
    foreach (var t in Templates.All)
    {
        var b = Templates.Create(t.Id, now);
        Check(b.Cards.Count >= 3, $"{t.Id}: zu wenig Karten");
        Check(b.Zoom >= 0.4 && b.Zoom <= 1, $"{t.Id}: Zoom {b.Zoom}");
    }
    var travel = Templates.Create("travel", now);
    var tl = Timeline.Parse(travel.Cards.First(c => c.Kind == CardKind.Timeline).Text, now);
    Check(tl.All(e => e.Date > now), "Zeitstrahl in der Vergangenheit");
    var rows = TableData.Parse(travel.Cards.First(c => c.Kind == CardKind.Table).Text);
    Near(TableData.Sums(rows)[1]!.Value, 850, "Summe");
    var mm = Templates.Create("mindmap", now);
    Check(mm.Cards.Count(c => c.IsArrow) == 3, "Mindmap-Pfeile");
});

Test("Eigene Vorlage: sichern, gleicher Name bekommt eine Zahl, anlegen mit neuen IDs", dir =>
{
    var store = new Store(Path.Combine(dir, "p.json"));
    var ed = new BoardEditor(new PinnwerkData());
    var top = ed.CreateBoard("Projekt");
    ed.AddSubBoard("Teil", 0, 0);
    var a = ed.AddCard(CardKind.Note, 0, 200)!; var b2 = ed.AddCard(CardKind.Note, 300, 200)!;
    ed.AddArrow(a.Id, b2.Id);
    ed.Select(new[] { a.Id }); ed.MoveToInbox();
    var p1 = Templates.Save(top, ed.Data, store);
    var p2 = Templates.Save(top, ed.Data, store);
    Check(Path.GetFileName(p2) == "Projekt 2.pinnwerk-vorlage", Path.GetFileName(p2));
    var boards = Templates.Load(p1, store.Media);
    Check(boards.Count == 2 && boards[1].ParentId == boards[0].Id, "Unterboard fehlt");
    Check(boards[0].Id != top.Id, "gleiche ID");
    Check(!boards[0].Cards.Any(c => c.InInbox) && !boards[0].Cards.Any(c => c.IsArrow), "Unsortiert oder Pfeil ins Leere");
    var card = boards[0].Cards.First(c => c.Kind == CardKind.Board);
    Check(card.TargetBoardId == boards[1].Id, "Board-Karte zeigt aufs Original");
    ed.AddBoards(boards);
    Check(ed.Data.Boards.Count == 4, "nicht angelegt");
});

// MARK: Spalten, Rahmen, Pfeile

Test("Spalte: Karten liegen untereinander, Spalte wächst, Einfügen an der Stelle", dir =>
{
    var col = new Card { Kind = CardKind.Column, X = 0, Y = 0, W = 260 };
    var a = new Card { H = 60 }; var b = new Card { H = 100 };
    ColumnLayout.Apply(col, new List<Card> { a, b });
    Near(a.Y, ColumnLayout.Header, "a.Y"); Near(b.Y, ColumnLayout.Header + 60 + ColumnLayout.Gap, "b.Y");
    Near(a.W, 240, "Breite");
    Near(col.H, ColumnLayout.Header + 60 + 8 + 100 + ColumnLayout.Padding, "Höhe");
    Check(ColumnLayout.InsertionIndex(new List<Card> { a, b }, 10) == 0 && ColumnLayout.InsertionIndex(new List<Card> { a, b }, 500) == 2, "Einfügestelle");
    ColumnLayout.Apply(col, new List<Card>());
    Near(col.H, ColumnLayout.Header + ColumnLayout.EmptyBody, "leer");
});

Test("Spalte: hineinziehen, herausziehen, Spalte bewegen nimmt Karten mit, Löschen nimmt sie mit", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var col = ed.AddCard(CardKind.Column, 200, 200)!;
    var n = ed.AddCard(CardKind.Note, 600, 600)!;
    ed.Checkpoint("Verschieben");
    ed.DropIntoColumn(col, 0);
    Check(n.ColumnId == col.Id && Math.Abs(n.X - (col.X + 10)) < 0.01, "nicht in der Spalte");
    ed.Select(new[] { col.Id });
    ed.MoveSelection(50, 0);
    Check(Math.Abs(n.X - (col.X + 10)) < 0.01, "Karte nicht mitgekommen");
    ed.Select(new[] { n.Id });
    ed.DetachFromColumns();
    Check(n.ColumnId is null, "nicht herausgelöst");
    ed.DropIntoColumn(col, 0);
    ed.Select(new[] { col.Id });
    Check(ed.Delete() == 2, "Karte nicht mitgelöscht");
});

Test("Rahmen: Mitglieder liegen ganz darin, fassen nur an Titel oder Rand", dir =>
{
    var f = new Card { Kind = CardKind.Frame, X = 0, Y = 0, W = 400, H = 300 };
    var inside = new Card { X = 50, Y = 60, W = 100, H = 80 };
    var half = new Card { X = 350, Y = 60, W = 100, H = 80 };
    var m = FrameGeometry.Members(f, new[] { f, inside, half }).ToList();
    Check(m.Count == 1 && m[0] == inside, "Mitglieder falsch");
    Check(FrameGeometry.Grabs(f, 200, 10, 1), "Titel nicht fassbar");
    Check(!FrameGeometry.Grabs(f, 200, 150, 1), "Innenfläche fasst");
    Check(FrameGeometry.Grabs(f, 2, 150, 1), "Rand nicht fassbar");
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var a = ed.AddCard(CardKind.Text, 100, 100)!;
    var frame = ed.AddFrame()!;
    Check(frame.Z < a.Z && frame.X < a.X && frame.Y + FrameGeometry.TitleHeight < a.Y, "Rahmen umschließt nicht");
    Check(ed.HitTest(frame.X + frame.W / 2, frame.Y + frame.H - 20) != frame, "Innenfläche trifft Rahmen");
    ed.Select(new[] { frame.Id });
    var followers = ed.Followers();
    ed.MoveSelection(30, 0, followers);
    Check(followers.Contains(a.Id) && Math.Abs(a.X - (frame.X + FrameGeometry.PaddingAround)) < 0.5, "Karte nicht mitgekommen");
});

Test("Pfeil: Enden mit Abstand am Kartenrand, nicht doppelt, umkehren", dir =>
{
    var e = ArrowGeometry.Endpoints(new R(0, 0, 100, 100), new R(300, 0, 100, 100))!.Value;
    Near(e.A.X, 106, "Start"); Near(e.B.X, 294, "Ende"); Near(e.A.Y, 50, "Höhe");
    var ed = new BoardEditor(Sample());
    var a = ed.Board!.Cards[0]; var b = ed.Board.Cards[1];
    Check(ed.AddArrow(a.Id, b.Id) != null, "kein Pfeil");
    Check(ed.AddArrow(a.Id, b.Id) is null, "doppelt");
    Check(ed.AddArrow(a.Id, a.Id) is null, "auf sich selbst");
    var arrow = ed.Board.Cards.First(c => c.IsArrow);
    Check(ed.HitTest(250, 82) == arrow, "Pfeil nicht getroffen");
    ed.Select(new[] { arrow.Id }); ed.ReverseArrows();
    Check(arrow.FromCard == b.Id, "nicht umgekehrt");
});

Test("Duplizieren nimmt Pfeile zwischen den Karten mit, Board-Karten werden Verknüpfungen", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var a = ed.AddCard(CardKind.Text, 0, 0)!; var b = ed.AddCard(CardKind.Text, 400, 0)!;
    ed.AddArrow(a.Id, b.Id);
    var sub = ed.AddSubBoard("U", 0, 300)!;
    ed.SelectAll();
    ed.Duplicate();
    Check(ed.Board!.Cards.Count(c => c.IsArrow) == 2, "Pfeil nicht kopiert");
    Check(ed.Board.Cards.Count(c => c.Kind == CardKind.Shortcut) == 1 && ed.Data.Boards.Count == 2, "Board-Karte falsch kopiert");
});

// MARK: Ablegen

Test("In Board legen und Unsortiert", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    var a = ed.CreateBoard("A");
    var b = ed.CreateBoard("B", open: false);
    ed.Open(a);
    var c = ed.AddCard(CardKind.Note, 0, 0)!;
    Check(ed.MoveToBoard(b) == 1 && b.Cards.Contains(c) && a.Cards.Count == 0, "nicht verschoben");
    ed.Undo();
    Check(ed.Board!.Cards.Count == 1, "Rückgängig");
    ed.SelectAll();
    ed.MoveToInbox();
    Check(ed.Board.Inbox.Count() == 1 && !ed.Board.OnCanvas.Any(), "nicht im Fach");
    ed.PlaceFromInbox(ed.Board.Inbox.First(), 500, 500);
    Check(ed.Board.OnCanvas.Count() == 1 && Math.Abs(ed.Board.Cards[0].CX - 500) < 1, "nicht auf der Fläche");
});

Test("Ein Board kann nicht in sein eigenes Unterboard", dir =>
{
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("A");
    var card = ed.AddSubBoard("U", 0, 0)!;
    var sub = ed.Data.Find(card.TargetBoardId)!;
    ed.Select(new[] { card.Id });
    Check(ed.MoveToBoard(sub) == 0, "in sich selbst gelegt");
});

// MARK: Inhalte

Test("Aufgaben: Bearbeiten behält Häkchen und Fälligkeit, leere Liste verschwindet", dir =>
{
    var due = new DateTime(2026, 12, 2, 9, 0, 0);
    var old = new List<TaskItem> { new() { Text = "Zelt", Done = true }, new() { Text = "Kocher", Due = due } };
    var merged = TaskList.Merge(old, "Neu\nZelt\n\nKocher 2");
    Check(merged.Count == 3, "Zahl");
    Check(merged[1].Done && merged[1].Text == "Zelt", "Häkchen verloren");
    Check(merged[2].Due == due && merged[2].Text == "Kocher 2", "Fälligkeit verloren");
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var t = ed.AddCard(CardKind.Tasks, 0, 0)!;
    ed.SetText(t, "a\nb\nc");
    Near(t.H, TaskLayout.Height(3), "Höhe");
    ed.ToggleTask(t, 1);
    Check(t.Items![1].Done && ed.UndoName == "Aufgabe erledigt", "Abhaken");
    Check(!ed.SetText(t, "  ") && ed.Board!.Cards.Count == 0, "leere Liste geblieben");
});

Test("Fälligkeit: Text und Erinnerungen", dir =>
{
    var now = new DateTime(2026, 12, 1, 12, 0, 0);
    Check(TaskList.DueText(now.Date.AddHours(9), now) == "Heute 09:00", "heute");
    Check(TaskList.DueText(now.Date.AddDays(1).AddHours(9), now) == "Morgen 09:00", "morgen");
    Check(TaskList.DueText(now.Date.AddDays(-1), now) == "Gestern", "gestern");
    Check(TaskList.DueText(new DateTime(2026, 12, 7), now) == "Mo., 7. Dez.", TaskList.DueText(new DateTime(2026, 12, 7), now));
    Check(TaskList.DefaultDue(now) == new DateTime(2026, 12, 2, 9, 0, 0), "Standard");
    var ed = new BoardEditor(new PinnwerkData()) { Now = () => now };
    ed.CreateBoard("B");
    var t = ed.AddCard(CardKind.Tasks, 0, 0, setup: c => c.Items = new() { new() { Text = "a" }, new() { Text = "b" } })!;
    ed.SetTaskDue(t, 0, now.AddMinutes(-1), true);
    ed.SetTaskDue(t, 1, now.AddHours(1), true);
    var due = ed.DueReminders();
    Check(due.Count == 1 && due[0].Item.Text == "a", "falsche Erinnerungen");
    ed.MarkReminded(due);
    Check(ed.DueReminders().Count == 0, "doppelt erinnert");
});

Test("Farbwerte: HEX, RGB, HSL lesen und umrechnen", dir =>
{
    var c = SwatchColor.Parse("#4A90D9")!.Value;
    Check(c.R == 0x4A && c.G == 0x90 && c.B == 0xD9, "hex");
    Check(c.Format("rgb") == "rgb(74, 144, 217)", c.Format("rgb"));
    Check(SwatchColor.Parse("rgb(74, 144, 217)")!.Value == c, "rgb lesen");
    var hsl = c.Format("hsl");
    var back = SwatchColor.Parse(hsl)!.Value;
    Check(Math.Abs(back.R - c.R) <= 2 && Math.Abs(back.G - c.G) <= 2 && Math.Abs(back.B - c.B) <= 2, $"hsl {hsl}");
    Check(SwatchColor.Parse("#fff")!.Value.IsLight && !SwatchColor.Parse("#123")!.Value.IsLight, "hell/dunkel");
    Check(SwatchColor.Parse("blau") is null, "Unsinn gelesen");
});

Test("Tabelle: Trenner, deutsche Zahlen, Summen", dir =>
{
    var rows = TableData.Parse("Was|Betrag|Notiz\nZelt|1.200,50 €|groß\nKocher|45 €|");
    Check(rows.Count == 3 && rows[0].Count == 3, "Zellen");
    var sums = TableData.Sums(rows);
    Check(sums[0] is null && sums[2] is null, "Text summiert");
    Near(sums[1]!.Value, 1245.5, "Summe");
    Check(TableData.FormattedSum(1245.5, rows.Skip(1).Select(r => r[1])) == "1.245,50 €", TableData.FormattedSum(1245.5, rows.Skip(1).Select(r => r[1])));
    Near(TableData.Number("1.200")!.Value, 1200, "Tausenderpunkt");
    Near(TableData.Number("12.5")!.Value, 12.5, "Dezimalpunkt");
    Check(TableData.Number("ab") is null, "Text als Zahl");
});

Test("Zeitstrahl: Datumsformate und Lage ohne Datum", dir =>
{
    var now = new DateTime(2026, 12, 1);
    var e = Timeline.Parse("2026-12-10 Start\n15.12. Mitte\nohne Datum\n20. Dezember 2026 Ende\n1.1.27 Neujahr", now);
    Check(e[0].Date == new DateTime(2026, 12, 10) && e[0].Text == "Start", "ISO");
    Check(e[1].Date == new DateTime(2026, 12, 15), "d.m.");
    Check(e[2].Date is null && e[2].Text == "ohne Datum", "ohne");
    Check(e[3].Date == new DateTime(2026, 12, 20), "Monatsname");
    Check(e[4].Date == new DateTime(2027, 1, 1), "kurzes Jahr");
    var p = Timeline.Positions(e);
    Near(p[0], 0, "Anfang"); Near(p[4], 1, "Ende");
    Check(p[2] > p[1] && p[2] < p[3], "Lage ohne Datum");
});

Test("Kanban: lesen, unverändert zurückschreiben, verschieben", dir =>
{
    var text = "# Offen\nA\nB\n# Läuft\n# Fertig\nC";
    var k = KanbanBoard.Parse(text);
    Check(k.Text == text, "nicht unverändert");
    Check(k.Move(0, 0, 1, 0) && k.Lanes[1].Items[0] == "A", "zwischen Spalten");
    Check(k.Move(2, 0, 0, 0) && k.Lanes[0].Items[0] == "C", "nach vorne");
    Check(k.Move(0, 0, 0, 2) && k.Lanes[0].Items[1] == "C", "innerhalb");
    var size = KanbanLayout.Size(k);
    var card = new Card { X = 0, Y = 0, W = size.W, H = size.H };
    var r = KanbanLayout.ItemRect(card, 3, 1, 0);
    Check(KanbanLayout.ItemAt(card, k, r.CX, r.CY) == (1, 0), "Treffer");
    Check(KanbanLayout.DropAt(card, k, KanbanLayout.Lane(card, 3, 2).CX, card.H - 5)?.Lane == 2, "Ablegen");
});

Test("Einfügen mit Verstand: Links, Aufgaben, Tabelle, Text", dir =>
{
    Check(SmartPaste.Classify("https://a.de\nhttps://b.de").Kind == SmartPaste.Kind.Links, "Links");
    var t = SmartPaste.Classify("- Brot\n- [x] Milch\n- Käse");
    Check(t.Kind == SmartPaste.Kind.Tasks && t.Tasks.Count == 3, "Aufzählung");
    var box = SmartPaste.Classify("[x] Milch\n[ ] Brot");
    Check(box.Kind == SmartPaste.Kind.Tasks && box.Tasks[0].Done && box.Tasks[0].Text == "Milch", "Kästchen");
    Check(SmartPaste.Classify("Eier\nMehl\nZucker").Kind == SmartPaste.Kind.Tasks, "kurze Zeilen");
    Check(SmartPaste.Classify("a\tb\nc\td").Kind == SmartPaste.Kind.Table, "Tabelle");
    Check(SmartPaste.Classify("Das ist ein langer Absatz. Er hat Sätze. Und noch mehr Sätze, die weitergehen.\nZweite Zeile mit Satz. Und noch einer.").Kind == SmartPaste.Kind.Text, "Absatz");
    Check(SmartPaste.Classify("nur eine Zeile").Kind == SmartPaste.Kind.Text, "eine Zeile");
});

Test("Links: Adressen, Domain, Spotify", dir =>
{
    Check(LinkAddress.Strict("https://www.beispiel.de/x") != null && LinkAddress.Strict("www.beispiel.de") is null, "streng");
    Check(LinkAddress.Parse("www.beispiel.de")?.ToString() == "https://www.beispiel.de/", "großzügig");
    Check(LinkAddress.Strict("Hallo Welt") is null && LinkAddress.Strict("javascript:alert(1)") is null, "kein Link");
    Check(LinkAddress.Domain("https://www.beispiel.de/x") == "beispiel.de", "Domain");
    Check(SpotifyLink.Uri("https://open.spotify.com/intl-de/track/abc123?si=x") == "spotify:track:abc123", "Spotify");
    Check(SpotifyLink.Uri("https://example.com/track/1") is null, "kein Spotify");
});

Test("Anordnen: Raster, Reihe, Stapel, ausrichten, verteilen", dir =>
{
    var r = new List<R> { new(0, 0, 100, 50), new(300, 10, 100, 50), new(50, 200, 100, 50) };
    var row = Arrange.Layout(r, ArrangeMode.Row);
    Check(row[0] == (0, 0) && row[2] == (124, 0) && row[1] == (248, 0), $"Reihe {string.Join(";", row)}");
    var stack = Arrange.Layout(r, ArrangeMode.Stack);
    Check(stack[0] == (0, 0) && stack[1] == (0, 74) && stack[2] == (0, 148), "Stapel");
    Check(Arrange.Layout(r, ArrangeMode.AlignLeft).All(p => p.X == 0), "links");
    var dh = Arrange.Layout(r, ArrangeMode.DistributeH);
    Check(dh[0].X == 0 && dh[1].X == 300 && dh[2].X == 150, "verteilen");
    var grid = Arrange.Layout(new List<R> { new(0, 0, 10, 10), new(0, 0, 10, 10), new(0, 0, 10, 10), new(0, 0, 10, 10) }, ArrangeMode.Grid);
    Check(grid.Distinct().Count() == 4, "Raster überlappt");
});

Test("Einrasten findet Kanten und Mitten bis 6 Punkte", dir =>
{
    var s = Snap.Find(new R(104, 300, 100, 50), new[] { new R(100, 0, 100, 50) }, 6);
    Near(s.DX, -4, "x"); Near(s.DY, 0, "y");
    Check(s.VerticalGuides.Contains(100), "Hilfslinie");
    var none = Snap.Find(new R(120, 300, 100, 50), new[] { new R(100, 0, 100, 50) }, 6);
    Near(none.DX, 0, "zu weit");
});

Test("Mindmap: Kinder rechts, mittig, ohne Überlappung; Tab und Return", dir =>
{
    var root = Guid.NewGuid(); var k = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
    var sizes = k.Append(root).ToDictionary(x => x, _ => Mindmap.NodeSize);
    var l = Mindmap.Layout(root, new R(0, 0, 180, 56), new Dictionary<Guid, List<Guid>> { [root] = k }, sizes);
    Check(k.All(x => l[x].X == 180 + Mindmap.HGap), "nicht rechts");
    Near((l[k[0]].Y + l[k[2]].Bottom) / 2, 28, "nicht mittig");
    Check(l[k[1]].Y >= l[k[0]].Bottom + Mindmap.VGap - 0.5, "Überlappung");
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var top = ed.AddCard(CardKind.Note, 0, 0)!;
    var c1 = ed.AddMindmapNode(top.Id, sibling: false)!;
    var c2 = ed.AddMindmapNode(c1.Id, sibling: true)!;
    Check(ed.MindmapParent(c2.Id) == top.Id && ed.Board!.Cards.Count(c => c.IsArrow) == 2, "Geschwister");
    ed.Revert();
    Check(ed.Board!.Cards.Count == 3, "Rückgängig nimmt Karte samt Pfeil");
});

Test("Radierer löscht ganze Striche, Strich wird vereinfacht", dir =>
{
    var pts = Enumerable.Range(0, 50).Select(i => (X: (double)i, Y: 0.0)).ToList();
    Check(Pens.Simplify(pts).Count == 2, "nicht vereinfacht");
    var ed = new BoardEditor(new PinnwerkData());
    ed.CreateBoard("B");
    var s = ed.AddStroke(new List<(double, double)> { (0, 0), (50, 50), (100, 0) }, "marker", "coral")!;
    Check(s.StrokeWidth == 6 && s.Points!.Count == 6, "Strich");
    Check(!ed.Erase(50, 0, 4, true), "daneben gelöscht");
    Check(ed.Erase(50, 50, 4, true) && ed.Board!.Cards.Count == 0, "nicht gelöscht");
});

Test("Anordnen-Ebenen: nach vorne, ganz nach hinten", dir =>
{
    var ed = new BoardEditor(Sample());
    var a = ed.Board!.Cards[0];
    ed.Select(new[] { a.Id });
    ed.Reorder(1);
    Check(a.Z > ed.Board.Cards[1].Z, "nicht nach vorne");
    ed.Reorder(-2);
    Check(a.Z == 0, "nicht ganz nach hinten");
});

Test("Nur LinkPreview.cs darf ins Netz", dir =>
{
    var src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src"));
    var hits = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
        .Where(f => File.ReadAllText(f).Contains("HttpClient") || File.ReadAllText(f).Contains("WebRequest") || File.ReadAllText(f).Contains("Socket"))
        .Select(Path.GetFileName).ToList();
    Check(hits.Count == 1 && hits[0] == "LinkPreview.cs", "Netzzugriff in: " + string.Join(", ", hits));
});

Console.WriteLine($"\n{passed} bestanden, {failed} fehlgeschlagen");
try { Directory.Delete(root, recursive: true); } catch { }
return failed == 0 ? 0 : 1;
