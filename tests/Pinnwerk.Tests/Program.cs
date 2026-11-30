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

Console.WriteLine($"\n{passed} bestanden, {failed} fehlgeschlagen");
try { Directory.Delete(root, recursive: true); } catch { }
return failed == 0 ? 0 : 1;
