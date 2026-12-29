# Entwicklung

Godot 4.7.2 in der .NET-Variante, C#. Das Spiel ist ein Godot-Projekt in `game/`. Bezeichner im Code sind englisch, Texte und Kommentare deutsch.

Bis Version 4.3 hieß das Spiel Treibgut. Nur der Spielstand trägt den Namen noch (`custom_user_dir_name` in `game/project.godot`, `user://treibgut.save` und die erste Zeile darin), damit alte Stände weiter laden.

## Aufbau und Prüfen
- `Sim.cs` ist das ganze Spiel ohne Darstellung, `Body.cs` Körper und Pulsweg, `Parts.cs` die Teile und ihre Texte, `Recipes.cs` die Baurezepte, `Foes.cs` Gegner und Wege, `Bosses.cs` das Verhalten der drei Bosse, `Cave.cs` die Form der Höhlen und die Wegsuche, `Terrain.cs` was darin steht, `Scenery.cs` ihr Bild, `Songs.cs` die Lieder der Klangsteine, `Tuning.cs` alle Spielwerte, `Main.cs` Eingabe, Bauen mit der Maus, Rückmeldung und Spielstand, `Skin.cs` Organe, Adern und Herz der Körper, `Living.cs` der Shader für Haut, Zellen und Steine und alle weichen Grundformen, `Brush.cs` das eine Dreiecksnetz je Ebene (`Paint`), `View.cs` und `Hud.cs` das übrige Bild, `Sounds.cs` die Geräusche, `Meter.cs` die Zeitmessung, `Speed.cs` der Messlauf, `Bots.cs` die Testspieler.
- Protokoll mit Wegen, Bauplänen und Toden: `game/logs/heart-of-the-sea.log`, ältere daneben. Spielstand: `user://treibgut.save`, mit `-- --player=Name` ein eigener je Person. Entdeckte Rezepte, Siege und Bestzeit liegen daneben als `.rezepte`.
- Im Ordner `game` erst `dotnet build HeartOfTheSea.csproj`, dann mit der `_console.exe` von Godot. Die Läufe sind unabhängig und dürfen gleichzeitig laufen, jeder mit eigenem `--log-file`:
  - `--headless --path . -- --selftest`: Regeln, Bauen, Speichern
  - `--headless --path . -- --balance`: Bots mit verschiedenen Bauweisen spielen je 40 Durchgänge, `--balance=60` genauer, `--balance=40,Mine,Wake` nur einzelne Bauweisen. Sinnvolles Bauen gewinnt oft, aber nicht immer. Kein einzelner Trick darf reichen. Je Waffe ein Bot: alle über 50 %, höchstens 35 Punkte auseinander, und jeder kämpft wirklich mit seiner Waffe. Nachstimmen in `Tuning.Craft`.
  - `--headless --path . -- --bosses`: Bots spielen bis zu den Bossen, nennt Siege und Dauer je Boss. `--bosses=Läufe,Tiefe` genauer oder früher Schluss
  - `--path . -- --shots=C:/ordner --part=a`: Einstieg, Bauen, Pause, Tod, Verschmelzen und Rezeptbuch mit echter Maus und Tastatur
  - `--path . -- --shots=C:/ordner --part=b`: Bot spielt einen Durchgang mit echter Maus und Tastatur
  - `--path . -- --shots=C:/ordner --part=c`: zeigt alle Orte, prüft Perlen und Lieder mit der Maus, schreibt `ton.wav` mit dem Ton
  - `--path . -- --shots=C:/ordner --part=d`: Ringe, brüchiger Fels, Schub-Teile, Drehen, Herz der Tiefe und Endbildschirm
  - `--path . -- --shots=C:/ordner --part=e`: alle Abschnitte der drei Bosse
  - `--path . -- --shots=C:/ordner --part=t`: misst das Tempo in sieben schweren Szenen (`--take=ruhe,schwarm` für einzelne), einzeln laufen lassen. Die Prüfsummen zeigen, ob eine Änderung nur schneller oder auch anders spielt.
  - `--path . --write-movie C:/ordner/x.avi --fixed-fps 60 -- --shots=C:/ordner --part=f --take=raucher`: filmt eine Szene zum Vorzeigen mit naher Kamera und aufgeräumter Anzeige (`Film.cs`: bauen, ringe, gefecht, quallen, raucher, leviathan, herz).
- Mit `DOTNET_gcServer=1` läuft die Balance deutlich schneller, bei gleichem Ergebnis.

## Optik: Biolumineszenz
- Leitregel: Die Zellen sind präzise, der Körper ist organisch. Weiche Ränder, durchscheinendes Gewebe, keine schwarzen Umrisse.
- Freund ist glatt und türkis, Feind gezackt und rot. Form und Farbe immer zusammen. Eigene Effekte nie rot.
- Nichts addiert sich, kein Aufhellen ganzer Zellen. Feindliche Geschosse liegen in `ThreatLayer` über allem.
- Licht kommt immer von oben links, auch bei gedrehtem Körper.
- Weiche Formen aus `Living.cs` nehmen statt `DrawLine`, `DrawArc` und `DrawCircle`: `Dot`, `Soft`, `Halo` (Kreis), `Beam` (Linie), `Tail` (Schweif), `Bubble`, `Stone`. Jede Ebene zeichnet zwischen `Paint.Begin` und `Paint.End` in ein einziges Netz, und nur, was im Bild ist. Direkte Zeichenaufrufe von Godot dazwischen brechen das Netz auf und kosten Bildrate.

## Webversion
- Liegt in `web/`: dasselbe C# aus `game/scripts/`, dazu in `web/godot/` eine kleine eigene Nachbildung der benutzten Godot-Klassen und in `web/wwwroot/host.js` Bild (WebGL2), Schrift, Ton und Spielstand im Browser. Godot selbst kann C# nicht ins Web ausgeben.
- Nutzt das Spiel eine neue Godot-Funktion, bricht der Web-Bau ab, bis sie in `web/godot/` steht. Nach Änderungen am Spiel deshalb auch das Web bauen. Unterschiede stehen im Spielcode hinter `#if WEB`.
- Ausprobieren: `Heart of the Sea im Browser starten.cmd`. Bauen: in `web` `dotnet publish -c Release -o dist`, die fertige Seite ist `web/dist/wwwroot` und läuft auf jedem einfachen Webspace.
- In eine Webseite einbauen: `node einbauen.mjs <Ordner der Webseite>`. Das Skript erwartet dort `site/` und `tools/seitendateien.txt`, hängt Kennungen gegen alte Browserstände an und nimmt den Testmodus heraus.
- Testen: mit `-p:Tests=true` in einen anderen Ordner bauen, `node server.mjs <Ordner>/wwwroot 8200 <Ablage>`, dann `http://localhost:8200/?test=--shots=/x%20--part=a`. Alle Läufe außer dem Film gehen auch dort, Bilder und `log.txt` landen in der Ablage.
