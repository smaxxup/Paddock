# Paddock – Anleitung

Paddock ordnet Ihren Windows-Desktop mit halbtransparenten Kästen, den **Paddocks**. Diese Anleitung richtet sich an
alle Anwenderinnen und Anwender – Programmierkenntnisse sind nicht nötig.

*English version: [../en/user-guide.md](../en/user-guide.md)*

## Inhalt

1. [Was Paddock macht](#1-was-paddock-macht)
2. [Installation](#2-installation)
3. [Der erste Start](#3-der-erste-start)
4. [Paddocks bedienen](#4-paddocks-bedienen)
5. [Mit Symbolen arbeiten](#5-mit-symbolen-arbeiten)
6. [Tastatur und Maus im Überblick](#6-tastatur-und-maus-im-überblick)
7. [Das Tray-Menü](#7-das-tray-menü)
8. [Das Paddock-Menü](#8-das-paddock-menü)
9. [Ordner-Paddocks](#9-ordner-paddocks)
10. [Regeln und Aufräumen](#10-regeln-und-aufräumen)
11. [Symbolgröße](#11-symbolgröße)
12. [Suche](#12-suche)
13. [Alles ausblenden](#13-alles-ausblenden)
14. [Layouts für verschiedene Monitor-Setups](#14-layouts-für-verschiedene-monitor-setups)
15. [Widgets, Profile und Spielmodus](#15-widgets-profile-und-spielmodus)
16. [Snapshots und Backups](#16-snapshots-und-backups)
17. [Portabler Modus](#17-portabler-modus)
18. [Hilfe bei Problemen](#18-hilfe-bei-problemen)
19. [Deinstallieren](#19-deinstallieren)

---

## 1. Was Paddock macht

- Es legt **Kästen** auf den Desktop, in denen Ihre Desktopsymbole gesammelt werden – z. B. „Programme“,
  „Dokumente“, „Projekte“.
- Neue Dateien werden über **Regeln automatisch einsortiert** (z. B. alle Verknüpfungen nach „Programme“).
- Ein Paddock kann auch **einen beliebigen Ordner** live anzeigen (z. B. Downloads) – ein *Ordner-Paddock*.
- Ein Paddock kann ein **Widget** zeigen: Serverstatus, Kalender, Aufgabenliste, Spiele und mehr.
- **Doppelklick** auf den freien Desktop blendet alle Paddocks aus, ein weiterer Doppelklick wieder ein.
- Mit **Strg+Alt+F** finden Sie jede Datei auf dem Desktop in einer Sekunde.

Paddock ist für den Windows-Explorer ungefährlich: Es läuft als eigenes Programm und *versteckt* die Desktopsymbole
des Explorers nur, solange es läuft. Wenn Sie Paddock beenden, ist alles wieder genau wie vorher.

## 2. Installation

1. Laden Sie auf der GitHub-Seite des Projekts unter **Releases** die neueste Datei
   `Paddock-<version>-win-x64.zip` herunter.
2. Entpacken Sie die ZIP-Datei in einen Ordner Ihrer Wahl, z. B. `C:\Users\<Name>\AppData\Local\Programs\Paddock`
   (dorthin kommen Sie, indem Sie `%LOCALAPPDATA%\Programs` in die Adresszeile des Explorers eingeben).
3. Doppelklicken Sie auf `Paddock.exe`.

Hinweise:

- Es ist keine Installation und es sind keine Administratorrechte nötig. .NET muss nicht installiert sein – es ist
  bereits enthalten.
- Windows **SmartScreen** meldet eventuell „Der Computer wurde durch Windows geschützt“, weil das Programm nicht
  digital signiert ist. Klicken Sie auf *Weitere Informationen* → *Trotzdem ausführen*.
- Wenn Sie ein anderes Desktop-Organizer-Programm verwenden, **beenden Sie es vorher**. Zwei Organizer gleichzeitig
  kommen sich in die Quere.
- Voraussetzung: Windows 10 oder Windows 11, 64 Bit.

## 3. Der erste Start

Beim ersten Start legt Paddock eine Startaufteilung an:

| Paddock | Inhalt |
|---|---|
| **Programme** | Alle Verknüpfungen von Ihrem Desktop |
| **Dokumente** | PDF-, Word-, Excel-, PowerPoint-, Text- und OpenDocument-Dateien |
| **Desktop** | Alles andere – das ist das *Sammel-Paddock* |
| **Downloads** | Live-Ansicht Ihres Download-Ordners (Ordner-Paddock) |

Gleichzeitig werden die Desktopsymbole des Explorers ausgeblendet – Ihre Dateien erscheinen jetzt in den Paddocks.
Dabei wurde nichts verschoben oder verändert: Die Dateien liegen weiterhin auf dem Desktop, Paddock zeigt sie nur
anders an.

Im Infobereich der Taskleiste (unten rechts neben der Uhr, eventuell hinter dem Pfeil ^ versteckt) erscheint das
Paddock-Symbol. Ein **Rechtsklick** darauf öffnet das Hauptmenü.

Die Sprache richtet sich nach Windows: Deutsch auf einem deutschen Windows, sonst Englisch. Fest wählen lässt sie sich
unter *Einstellungen …* → *Allgemein* → *Sprache / Language*.

Tipp: Damit Paddock automatisch startet, wählen Sie im Tray-Menü *Einstellungen …* → *Mit Windows starten*.

## 4. Paddocks bedienen

**Paddock anlegen**
- Halten Sie auf einer freien Stelle des Desktops die **rechte Maustaste** gedrückt und ziehen Sie ein Rechteck auf.
  Loslassen, Namen eingeben, fertig.
- oder Tray-Menü → *Neues Paddock*,
- oder Rechtsklick auf ein Paddock → *Neues Paddock* → *Für Desktop-Elemente*. Das neue Paddock wird daneben platziert.

Ein normaler Rechtsklick auf den freien Desktop öffnet weiterhin das gewohnte Windows-Desktopmenü.

**Verschieben** – an der Titelleiste ziehen. Paddocks rasten an einem feinen Raster und an den Kanten anderer
Paddocks ein. Halten Sie beim Ziehen **Alt** gedrückt, um frei zu platzieren. Paddocks lassen sich auch auf einen
anderen Monitor ziehen. Unter *Einstellungen → Darstellung → Abstände* legen Sie einen festen Rand zum Bildschirm und
den Abstand zwischen Paddocks fest.

**Größe ändern** – am rechten Rand, am unteren Rand oder an der Ecke unten rechts ziehen.

**Einklappen** – Doppelklick auf die Titelleiste oder Klick auf den kleinen Pfeil-Knopf rechts im Titel. Dann bleibt
nur die Titelleiste stehen. Fahren Sie mit der Maus über ein eingeklapptes Paddock, klappt es vorübergehend auf und
kurz nach dem Verlassen wieder zu.

**Umbenennen, Farbe, Löschen** – Rechtsklick auf die Titelleiste (siehe [Paddock-Menü](#8-das-paddock-menü)).
Beim Löschen eines Paddocks werden niemals Dateien gelöscht: Seine Symbole erscheinen einfach wieder im
Sammel-Paddock.

**Sammel-Paddock** – Ein Paddock kann das *Sammel-Paddock* sein. Es bekommt alle Desktop-Elemente, die sonst nirgends
einsortiert sind. Ohne Sammel-Paddock werden nicht einsortierte Elemente gar nicht angezeigt – behalten Sie also eines.

## 5. Mit Symbolen arbeiten

| Aktion | Ergebnis |
|---|---|
| Doppelklick auf ein Symbol | Öffnet es |
| Strg + Doppelklick | Zeigt die Datei im Explorer |
| Klick, Strg+Klick, Umschalt+Klick | Ein / mehrere Symbole auswählen |
| Rechtsklick auf ein Symbol | Das normale Windows-Kontextmenü (Öffnen mit, Senden an, Eigenschaften …) sowie *Im Explorer anzeigen* und *Aus diesem Paddock entfernen* |
| Symbol in ein anderes Paddock ziehen | Verschiebt es dorthin **nur in der Anzeige** – die Datei bleibt auf dem Desktop |
| Symbol auf ein anderes Symbol fallen lassen | Fügt es an dieser Stelle ein (manuelle Reihenfolge) |
| Dateien aus dem Explorer in ein Paddock ziehen | **Verschiebt** die Dateien auf den Desktop und zeigt sie in diesem Paddock. Mit gedrückter **Strg**-Taste wird **kopiert**. |
| Symbol aus einem Paddock in ein Explorer-Fenster ziehen | Normales Windows-Verhalten (gleiches Laufwerk: verschieben, anderes Laufwerk: kopieren) |

*Aus diesem Paddock entfernen* legt das Element zurück ins Sammel-Paddock.

Was Sie von Hand in ein Paddock ziehen, hat immer Vorrang vor den automatischen Regeln.

## 6. Tastatur und Maus im Überblick

Klicken Sie zuerst ein Symbol in einem Paddock an, dann:

| Taste | Wirkung |
|---|---|
| **Enter** | Ausgewählte Elemente öffnen |
| **Strg+Enter** | Im Explorer anzeigen |
| **Entf** | In den Papierkorb |
| **Umschalt+Entf** | Endgültig löschen (mit Rückfrage) |
| **F2** | Umbenennen |
| **Strg+A** | Alles in diesem Paddock auswählen |
| **Strg+C / Strg+X** | Kopieren / Ausschneiden (funktioniert zusammen mit dem Explorer) |
| **Strg+V** | In dieses Paddock einfügen (Dateien landen auf dem Desktop bzw. bei einem Ordner-Paddock in dessen Ordner) |
| **Pfeiltasten** | Auswahl bewegen |
| **Esc** | Auswahl aufheben |
| **Strg + Mausrad** | Symbole in diesem Paddock größer / kleiner |

Überall:

| Tastenkürzel / Geste | Wirkung |
|---|---|
| **Strg+Alt+F** | Suche |
| **Strg+Alt+H** | Alle Paddocks aus-/einblenden |
| Doppelklick auf den freien Desktop | Alle Paddocks aus-/einblenden |
| Mit rechter Maustaste auf dem freien Desktop ziehen | Neues Paddock anlegen |
| Doppelklick auf das Tray-Symbol | Suche |
| **Alt** beim Verschieben / Größe ändern | Kein Einrasten |

Die Tastenkürzel ändern Sie unter Tray → *Einstellungen …* → *Tastenkürzel*: ins Feld klicken und die neue
Kombination drücken.

## 7. Das Tray-Menü

Rechtsklick auf das Paddock-Symbol im Infobereich:

| Eintrag | Bedeutung |
|---|---|
| *Suchen* | Suche öffnen (Strg+Alt+F) |
| *Paddocks aus-/einblenden* | Alle Paddocks aus-/einblenden (Strg+Alt+H) |
| *Neues Paddock* | Neues Paddock für Desktop-Elemente |
| *Neues Ordner-Paddock …* | Neues Ordner-Paddock – Sie wählen einen Ordner |
| *Neues Widget ▸* | Neues Widget-Paddock (z. B. Homelab) |
| *Profil* | Zwischen Profilen umschalten (siehe [Abschnitt 15](#15-widgets-profile-und-spielmodus)) |
| *Regeln & Aufräumen …* | Regelübersicht und Aufräum-Vorschau |
| *Sicherung ▸* | *Snapshot erstellen …*, *Backup wiederherstellen …* und *Aus anderem Organizer importieren …* (siehe [Abschnitt 16](#16-snapshots-und-backups)) |
| *Einstellungen …* | Einstellungsfenster (siehe unten) |
| *Beenden* | Paddock beenden – die Explorer-Symbole kommen zurück |

Ist die Update-Prüfung eingeschaltet und gibt es eine neue Version, steht ganz oben zusätzlich
*Update verfügbar: Paddock x.y.z …* – ein Klick öffnet die Download-Seite. Heruntergeladen wird nichts automatisch.

**Das Einstellungsfenster** hat diese Reiter:

| Reiter | Inhalt |
|---|---|
| *Allgemein* | Sprache, Mit Windows starten, Explorer-Desktopsymbole ausblenden, Doppelklick blendet aus, Rechts ziehen erstellt Paddock, Aufklappen beim Darüberfahren, tägliche Update-Prüfung (standardmäßig aus) |
| *Darstellung* | Symbolgröße für alle Paddocks, Einrasten-Raster, Abstände zum Bildschirmrand und zwischen Paddocks, Farben, Ecken und Hell/Dunkel |
| *Tastenkürzel* | Suchen und Aus-/Einblenden – ins Feld klicken und die Kombination drücken; Entf entfernt sie |
| *Gaming-Modus* | Vollbild erkennen, Paddocks ausblenden, Widgets pausieren |
| *Plugins* | Widget-Plugins ein- und ausschalten, installieren und entfernen, siehe [Abschnitt 15](#15-widgets-profile-und-spielmodus) |
| *Erweitert* | Anbindung an den Desktop, Anzahl der Backups, Aufräum-Intervall, Konfigurationsdatei und Datenordner, Protokoll zur Fehlersuche |

## 8. Das Paddock-Menü

Rechtsklick auf die Titelleiste eines Paddocks oder auf eine freie Stelle darin:

| Eintrag | Bedeutung |
|---|---|
| *Umbenennen …* | Namen ändern |
| *Farbe* | Hintergrundfarbe: Standard, Graphit, Blau, Grün, Violett, Rot, Hell, Unsichtbar |
| *Sortieren nach* | Manuell, Name, Typ, Änderungsdatum |
| *Ansicht* | Nur bei Ordner-Paddocks: Symbole oder Liste (Name, Datum, Größe) |
| *Symbolgröße* | Symbolgröße nur für dieses Paddock, oder *Wie alle Paddocks* |
| *Höhe automatisch anpassen* | Die Höhe folgt dem Inhalt, höchstens bis zum nächsten Paddock darunter oder zum Bildschirmrand. Ziehen an der Unterkante schaltet das wieder aus. Nicht bei Widgets |
| *Einklappen / Ausklappen* | Auf die Titelleiste reduzieren / wieder aufklappen |
| *Dateitypen automatisch aufnehmen …* | Dateitypen auswählen, die von selbst in dieses Paddock kommen, siehe [Dateitypen zuordnen](#dateitypen-einem-paddock-zuordnen) |
| *Sammel-Paddock (alles Unsortierte)* | Dieses Paddock zum Sammel-Paddock machen |
| *Ordner wählen … / Im Explorer öffnen / Zum Stammordner* | Nur bei Ordner-Paddocks |
| *Widget bearbeiten …* | Nur bei Widgets: Einstellungen ändern |
| *Neues Paddock* | Neues Paddock neben diesem anlegen |
| *Paddock löschen …* | Dieses Paddock löschen (Dateien werden nie gelöscht) |

## 9. Ordner-Paddocks

Ein Ordner-Paddock zeigt den Inhalt eines beliebigen Ordners – live, neue Dateien erscheinen sofort.

- Anlegen über Tray-Menü → *Neues Ordner-Paddock …* und Ordner auswählen.
- **Doppelklick auf einen Unterordner** öffnet ihn im Paddock; der **Zurück-Pfeil** in der Titelleiste geht wieder eine
  Ebene hoch. *Zum Stammordner* springt zum Ausgangsordner zurück.
- Dateien, die Sie auf ein Ordner-Paddock ziehen, werden in diesen Ordner **verschoben** (Strg = kopieren).
- Entf, F2, Kopieren/Einfügen funktionieren wie im Explorer.
- **Als Liste anzeigen:** Rechtsklick auf die Titelleiste → *Ansicht* → *Liste*. Jede Zeile zeigt Name, Datum und Größe; in
  schmalen Paddocks entfallen Datum und Größe.

Die Startaufteilung enthält ein Ordner-Paddock für Ihren Download-Ordner. Es funktioniert auch, wenn Sie den Download-Ordner
auf ein anderes Laufwerk verlegt haben.

## 10. Regeln und Aufräumen

### Sortierregeln

Regeln bestimmen, in welchem Paddock ein Desktop-Element erscheint. Sie ändern nur die **Anzeige** – an den Dateien
wird nichts verändert. Die Startaufteilung enthält zwei Regeln:

- *Verknüpfungen → Programme*: alle Verknüpfungen nach „Programme“.
- *Dokumente*: PDF-, Office- und Textdateien nach „Dokumente“.

Reihenfolge:
1. Was Sie von Hand in ein Paddock gezogen haben,
2. die erste passende Regel,
3. das Sammel-Paddock.

#### Dateitypen einem Paddock zuordnen

So kommen z. B. alle Bilder und PDFs, die Sie auf den freien Desktop ziehen, von selbst in ein bestimmtes Paddock:

1. Rechtsklick auf den Titel des Paddocks → *Dateitypen automatisch aufnehmen …*.
2. Haken Sie an, was hineinsoll – beliebig viele Gruppen (*Bilder*, *Videos*, *Archive* …) oder über den Pfeil einzelne
   Endungen. Was nicht in der Liste steht, tragen Sie unter *Weitere Endungen* ein.
3. *Übernehmen*.

Die Auswahl gilt auch für passende Dateien, die schon auf dem Desktop liegen. Von Hand einsortierte bleiben, wo sie
sind. Jeder Dateityp gehört zu einem Paddock: War er bisher einem anderen zugeordnet, wird er dort entfernt.
Ordner-Paddocks und Widgets haben diese Auswahl nicht.

#### Regeln mit weiteren Bedingungen

Regeln können den **Namen**, die **Dateiendung**, die **Art** (Datei, Ordner, Verknüpfung), das **Alter** in Tagen und
die **Größe** in MB prüfen. Solche Regeln bearbeiten Sie derzeit in der `config.json` (Tray → *Einstellungen …* → *Erweitert* → *Konfigurationsdatei bearbeiten*);
Änderungen gelten, sobald Sie die Datei speichern. Beispiele finden Sie in
[configuration.md → rules](../configuration.md#rules) (englisch).

Beispiel – alle Bilder der letzten 14 Tage in ein Paddock „Screenshots“:

```json
{
  "name": "Neue Bilder",
  "match": "All",
  "conditions": [
    { "field": "Extension", "op": "In", "value": "png,jpg,webp" },
    { "field": "AgeDays", "op": "LessThan", "value": "14" }
  ],
  "action": "AssignToPaddock",
  "targetPaddockId": "<id des Paddocks aus der config.json>"
}
```

### Aufräumregeln

Aufräumregeln **verschieben wirklich Dateien**, z. B. „Downloads älter als 30 Tage nach `Downloads\_Archiv\2026-03`“.

- Öffnen Sie Tray → *Regeln & Aufräumen …*. Das Fenster zeigt alle Regeln und – bei Aufräumregeln – eine Vorschau
  aller Dateien, die verschoben würden, und wohin.
- Entfernen Sie den Haken bei Dateien, die bleiben sollen, und klicken Sie auf *Ausgewählte verschieben*; dann bestätigen.
- Vorhandene Dateien am Ziel werden **niemals überschrieben**, solche Dateien werden übersprungen.
- Die mitgelieferte Regel *Alte Downloads archivieren* ist zunächst **ausgeschaltet**. Schalten Sie sie in der
  `config.json` ein (`"enabled": true`), wenn Sie sie nutzen möchten.
- Das Ziel darf auf einem anderen Laufwerk liegen. Das Original wird erst entfernt, wenn die Kopie vollständig ist.
- Hat eine Aufräumregel `"autoApply": true`, führt Paddock sie automatisch alle 30 Minuten aus (einstellbar) und meldet
  danach, was verschoben wurde. Testen Sie eine Regel zuerst mit der Vorschau.

Zielordner dürfen Datums-Platzhalter enthalten: `{yyyy}` (Jahr), `{MM}` (Monat), `{dd}` (Tag) – aus dem
Änderungsdatum der Datei – sowie Ordner-Platzhalter wie `{Downloads}`, `{Desktop}`, `{Documents}`, `{Pictures}`,
`{Music}`, `{Videos}` und `{Screenshots}`. Diese Platzhalter stimmen auch, wenn Sie die Ordner verlegt haben.

## 11. Symbolgröße

- **Für alle Paddocks:** Tray-Menü → *Einstellungen …* → *Darstellung* → *Symbolgröße*. *Wie der Desktop* übernimmt die Symbolgröße, die Sie für den
  Windows-Desktop eingestellt haben; alternativ Klein 32, Mittel 48, Groß 64, Sehr groß 96 oder Riesig 128 Pixel.
- **Für ein einzelnes Paddock:** **Strg** gedrückt halten und über dem Paddock am **Mausrad** drehen, oder Rechtsklick
  → *Symbolgröße*. *Wie alle Paddocks* entfernt die eigene Größe wieder.

Symbole werden immer in genau der Größe geladen, die Ihr Bildschirm braucht – sie bleiben bei jeder Skalierung scharf.

## 12. Suche

Drücken Sie **Strg+Alt+F** (oder Doppelklick auf das Tray-Symbol). Tippen Sie einen Teil des Namens – die Buchstaben
müssen nicht zusammenhängen, „wrdber“ findet „Word Bericht.docx“.

- **Pfeiltasten** wählen ein Ergebnis, **Enter** öffnet es, **Strg+Enter** zeigt es im Explorer, **Esc** schließt die Suche.
- Durchsucht wird alles, was in Ihren Paddocks angezeigt wird (auch der aktuelle Ordner von Ordner-Paddocks).

## 13. Alles ausblenden

Sie möchten einen aufgeräumten Desktop für ein Bildschirmfoto oder eine Präsentation? **Doppelklicken Sie auf eine
freie Stelle des Desktops** oder drücken Sie **Strg+Alt+H**: Alle Paddocks verschwinden. Noch einmal – und sie sind
wieder da.

Den Doppelklick können Sie unter Tray → *Einstellungen …* abschalten.

## 14. Layouts für verschiedene Monitor-Setups

Paddock merkt sich die Position Ihrer Paddocks **getrennt für jedes Monitor-Setup** – z. B. Notebook allein, Notebook
an der Dockingstation oder mit Beamer.

- Stecken Sie einen Monitor an oder ab, wird automatisch die passende Aufteilung geladen.
- Bei einem Setup, das Paddock noch nicht kennt, wird die ähnlichste bekannte Aufteilung verwendet.
- Positionen werden relativ zur Bildschirmgröße gespeichert; Paddocks landen daher nie außerhalb des sichtbaren
  Bereichs, auch nicht nach einer Auflösungsänderung.

Sie müssen nichts tun – ordnen Sie die Paddocks einfach in jedem Setup einmal an.

## 15. Widgets, Profile und Spielmodus

**Widgets** sind Paddocks, die Informationen statt Symbolen zeigen:

| Widget | Zeigt |
|---|---|
| Homelab | Ob Ihre Geräte und Server erreichbar sind, CPU/RAM, Notizen |
| Systemauslastung | Wie stark Prozessor, Arbeitsspeicher und Grafikkarte dieses PCs ausgelastet sind, mit Verlauf |
| JSON-Daten | Werte aus Webdiensten wie Proxmox, Uptime Kuma, Pi-hole |
| Skript | Ausgabe eines eigenen Skripts, z. B. in PowerShell oder Python |
| Mediensteuerung | Was gerade läuft, mit Cover und Knöpfen für Zurück, Wiedergabe/Pause und Weiter |
| Home Assistant | Sensoren live; Lichter, Schalter und Szenen per Klick |
| Bambu Lab | Druckstatus im Heimnetz: Fortschritt, Restzeit, Temperaturen, AMS |
| Spiele | Ihre installierten Steam-, Epic- und GOG-Spiele; Doppelklick startet |
| Kalender | Anstehende Termine aus Outlook oder Google, mit „Beitreten“-Knopf für Online-Besprechungen |
| Aufgaben | Eine Aufgabenliste zum Abhaken |
| Zuletzt verwendet | Zuletzt verwendete Dateien |

Aufgaben und „Zuletzt verwendet“ sind immer dabei. Die übrigen Widgets sind **Plugins**: Schalten Sie unter
*Einstellungen … → Plugins* ein, was Sie brauchen, und klicken Sie auf *Übernehmen*. Ausgeschaltete Plugins werden nicht
geladen und stellen keine Verbindungen her. *Plugin installieren …* fügt ein Plugin aus einer Zip-Datei hinzu – bitte nur
aus vertrauenswürdigen Quellen, denn Plugins laufen mit Ihren vollen Benutzerrechten. Schalten Sie ein Plugin aus oder
entfernen es, bleiben seine Paddocks samt Einstellungen erhalten und laufen weiter, sobald es wieder da ist.

Ein Widget legen Sie über das Tray-Menü an; die Einstellungen ändern Sie per Rechtsklick auf den Titel →
*Widget bearbeiten …*. Alle Einstellungen sind in [builtin-plugins.md](../builtin-plugins.md) beschrieben (englisch,
mit deutscher Kurzfassung je Widget).

**Profile** sind benannte Zusammenstellungen von Paddocks, z. B. *Arbeit* mit Projekt-Paddocks und Kalender und
*Gaming* nur mit dem Spiele-Widget. Umschalten über Tray-Menü → *Profil*, per Tastenkürzel oder automatisch nach
Uhrzeit.

**Spielmodus:** Starten Sie ein Spiel oder eine Präsentation im Vollbild, blendet Paddock die Paddocks aus (oder
wechselt zu Ihrem Gaming-Profil) und pausiert alle Widgets – so kostet nichts Leistung. Danach ist alles wieder da.

## 16. Snapshots und Backups

Paddock speichert jede Änderung automatisch und hebt die **letzten 20 Stände** als Backup auf.

- **Snapshot:** Tray → *Sicherung* → *Snapshot erstellen …*, Namen vergeben (z. B. „vor dem Umräumen“). Snapshots werden nie
  automatisch gelöscht.
- **Wiederherstellen:** Tray → *Sicherung* → *Backup wiederherstellen …* und ein Backup oder einen Snapshot wählen. Der aktuelle Stand
  wird vorher selbst gesichert – Sie können also immer zurück.
- Sollte die Konfigurationsdatei einmal beschädigt sein, lädt Paddock automatisch das neueste intakte Backup und gibt
  Ihnen Bescheid. Die defekte Datei bleibt als `.broken` erhalten.
- Starten Sie nach einer neueren eine ältere Paddock-Version, kann diese die Einstellungen nicht lesen. Sie meldet das, beendet
  sich und ändert nichts. Starten Sie dann die neuere Version.
- Hat eine ältere Version intakte Einstellungen einmal als beschädigt beiseitegelegt, bietet Paddock einmalig an, sie
  wiederherzustellen.
- **Von einem anderen Desktop-Organizer umsteigen:** Tray → *Sicherung* → *Aus anderem Organizer importieren …*. Kennt
  Paddock das Format, liest es die aktuelle Anordnung (oder eine Sicherungsdatei, die Sie wählen) und zeigt alle Boxen zur
  Auswahl. Übernommen werden Titel, Position, Größe, Ordneransichten und welches Symbol in welcher Box liegt – in derselben
  Reihenfolge. Flache Boxen werden etwas höher, damit die Beschriftungen passen. Vorher legt Paddock einen Snapshot an, das
  andere Programm wird nicht verändert. Beenden Sie es danach und schalten Sie seinen Autostart aus.

Alle Daten liegen in `%APPDATA%\Paddock` (in die Adresszeile des Explorers eingeben). Im Unterordner `backups` liegen
die Sicherungen.

## 17. Portabler Modus

Um Paddock z. B. vom USB-Stick zu starten oder alles in einem Ordner zu behalten:

- legen Sie neben `Paddock.exe` eine leere Datei namens `portable.txt` an.

Paddock speichert Konfiguration, Backups und Protokoll dann im Ordner `data` neben `Paddock.exe` statt in
`%APPDATA%\Paddock`.

## 18. Hilfe bei Problemen

**Meine Desktopsymbole sind weg!**
Paddock versteckt die Explorer-Symbole nur, solange es läuft. Wurde Paddock unsauber beendet (Absturz, im Task-Manager
beendet), können sie versteckt bleiben. Abhilfe:
1. Paddock erneut starten und über Tray → *Beenden* schließen, **oder**
2. Task-Manager öffnen (Strg+Umschalt+Esc), **Windows-Explorer** suchen, Rechtsklick → **Neu starten**.

Ihre Dateien wurden nie gelöscht – sie liegen weiterhin in Ihrem Desktop-Ordner.

**Ich möchte Paddock ausprobieren, ohne die Windows-Symbole zu verstecken.**
Tray → *Einstellungen …* → Haken bei *Explorer-Desktopsymbole ausblenden* entfernen, oder Paddock mit
`Paddock.exe --keep-explorer-icons` starten.

**Eine Datei fehlt in den Paddocks.**
Ohne Sammel-Paddock werden Elemente, die weder eine Regel noch Sie selbst einsortiert haben, nicht angezeigt.
Rechtsklick auf ein Paddock → *Sammel-Paddock (alles Unsortierte)*. Versteckte und Systemdateien werden nie angezeigt
(wie standardmäßig im Explorer).

**Ein Tastenkürzel funktioniert nicht.**
Ein anderes Programm verwendet es bereits; Paddock meldet das beim Start. Wählen Sie unter Tray → *Einstellungen …*
→ *Tastenkürzel* eine andere Kombination.

**Paddocks liegen über meinen Fenstern oder verschwinden bei Win+D.**
Bitte melden Sie das (siehe unten). Sehr hilfreich: vorher Tray → *Einstellungen …* → *Erweitert* → *Fensterreihenfolge
protokollieren* einschalten und warten, bis es wieder passiert. Das Protokoll zeigt dann, was die Paddocks bewegt hat
(Fensterklassen, keine Fenstertitel). Als Abhilfe können Sie in der Konfiguration im Abschnitt `settings`
`"attachMode": "BottomMost"` setzen.

**Beim Start von Paddock passiert nichts.**
Paddock läuft vermutlich schon – suchen Sie das Symbol im Infobereich (auch hinter dem Pfeil ^). Es läuft immer nur
eine Instanz.

**Meldung „config.json ungültig“.**
Die Konfiguration wurde mit einem Tippfehler gespeichert. Paddock arbeitet mit den bisherigen Einstellungen weiter.
Korrigieren Sie die Datei oder stellen Sie über das Tray-Menü ein Backup wieder her.

**Ein Problem melden**
Bitte legen Sie auf GitHub ein Issue an und geben Sie Windows-Version, Anzeige-Skalierung, Monitor-Setup und den
passenden Ausschnitt der Protokolldatei `%APPDATA%\Paddock\paddock.log` an. Prüfen Sie das Protokoll vorher auf
persönliche Dateinamen.

## 19. Deinstallieren

1. Tray → *Einstellungen …* → Haken bei *Mit Windows starten* entfernen.
2. Tray → *Beenden*.
3. Den Programmordner löschen und – wenn auch die Einstellungen weg sollen – `%APPDATA%\Paddock`.

Paddock schreibt sonst nichts in Ihr System. Der Autostart ist eine Aufgabe in der Windows-Aufgabenplanung
(*Paddock Autostart-…*) oder, falls Aufgaben nicht erlaubt sind, ein Registry-Eintrag; beides entfernt Schritt 1.
