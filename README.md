# Heart of the Sea

> Du baust deinen Körper aus dem, was du besiegt hast.

Ein Action-Roguelite in der Tiefsee, gebaut mit Godot und C#. Hauptsächlich mit Claude Code entwickelt.

**[Im Browser spielen](https://www.3waywebdesign.de/heart-of-the-sea/)** (auf Deutsch, am Computer mit Tastatur und Maus)

![Kampf gegen das Herz der Tiefe](showcase/herz-der-tiefe.webp)

## Worum es geht
Du bist ein schlagendes Herz. Jeder Herzschlag schickt einen Puls durch alle Teile, die an dir hängen, und jedes Teil tut etwas, wenn der Puls es erreicht: Harpunen schießen, Verstärker machen den Puls stärker, Flossen treiben dich an. Deine Gegner bestehen aus denselben Teilen. Was du ihnen abtrennst, baust du dir selbst an.

- 29 Teile, deren Wirkung davon abhängt, wo sie sitzen
- 16 Rezepte: Drei passende Teile verschmelzen zu einer stärkeren Zelle
- 7 Orte mit eigenen Regeln, die dich und deine Gegner gleich treffen
- 3 Bosse, zuletzt das Herz der Tiefe in Tiefe 11
- Alle Bilder und Geräusche entstehen im Code, es gibt keine einzige Bild- oder Tondatei im Spiel

| Bauen und verschmelzen | Flug durch die Ringe | Leviathan |
|---|---|---|
| ![Drei Teile verschmelzen](showcase/bauen-und-verschmelzen.webp) | ![Ein Körper schwimmt durch Blasenringe](showcase/flug-durch-die-ringe.webp) | ![Der Leviathan rennt an](showcase/leviathan.webp) |

## Steuerung
| Taste | Wirkung |
|---|---|
| W A S D | schwimmen |
| Leertaste | Schub |
| Maus | zielen, Teile mit links greifen und anbauen |
| Rechte Maustaste halten | Körper drehen |
| B | Rezeptbuch |
| Esc | Pause |

## Selbst starten
**Am PC (Windows):** [Godot 4.7.2 in der .NET-Variante](https://godotengine.org/download/archive/) und das .NET-SDK installieren, die Umgebungsvariable `HEART_GODOT` auf die Godot-exe setzen und `Heart of the Sea starten.cmd` öffnen. Oder den Ordner `game` in Godot öffnen.

**Im Browser:** Mit .NET-SDK und Node.js `Heart of the Sea im Browser starten.cmd` öffnen.

## Aufbau
| Ordner | Inhalt |
|---|---|
| `game/` | das Spiel als Godot-Projekt |
| `web/` | die Webversion: derselbe Spielcode, dazu eine kleine Nachbildung der benutzten Godot-Klassen für WebAssembly und WebGL2 |
| `docs/` | [Konzept](docs/KONZEPT.md) mit allen Grundregeln, [Entwicklung](docs/ENTWICKLUNG.md) mit Aufbau und Testläufen |
| `showcase/` | Bilder für diese Seite |

## Fremde Bestandteile
Die Webversion enthält die Schrift Open Sans und die .NET-Laufzeit. Die Lizenzen stehen in [`web/wwwroot/lizenzen.txt`](web/wwwroot/lizenzen.txt).
