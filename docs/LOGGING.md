# Logging — schema e lettura dei log

## Dove scrive l'app

L'app scrive log **JSONL** (un oggetto JSON per riga) nell'Isolated Storage
del telefono, cartella `logs/`:

```
{IsolatedStorage}/logs/20260101_120000_a1b2c3d4.jsonl   (sessione corrente)
{IsolatedStorage}/logs/20251231_090000_9f8e7d6c.jsonl   (sessioni precedenti)
```

Politica (`Logging/AppLog.cs`):

- un file per sessione, nome = `yyyyMMdd_HHmmss_<sessionid>.jsonl`;
- **rotazione** a 256 KB: superata la soglia il file viene chiuso e ne parte
  uno nuovo nella stessa sessione;
- **potatura** a 4 MB totali: i file più vecchi vengono eliminati;
- buffer in memoria con flush ogni 25 righe o 2 secondi, e flush esplicito su
  `App.Closing`/`Deactivated`;
- eventi `app/session_start` e `app/session_end` (con motivo) delimitano ogni
  sessione.

## Formato riga

```json
{"ts":"2026-01-01T12:00:00.0000000Z","lvl":"Info","cat":"net","ev":"http_response",
 "msg":"HTTP 200","sid":"a1b2c3d4","seq":42,
 "data":{"method":"GET","url":"https://www.reddit.com/r/csharp/hot.json",
         "status":200,"ms":312,"bytes":48211}}
```

| Campo | Tipo | Significato |
|---|---|---|
| `ts` | stringa ISO-8601 UTC | timestamp |
| `lvl` | `Verbose/Debug/Info/Warn/Error/Critical` | livello |
| `cat` | stringa | categoria: `app`, `nav`, `net`, `auth`, `ui`, `cache`, `tile`, `err` |
| `ev` | stringa | nome evento (snake_case) |
| `msg` | stringa | messaggio leggibile |
| `sid` | stringa | id sessione |
| `seq` | int | progressivo monotono per sessione |
| `data` | oggetto | payload strutturato (opzionale) |

Eventi principali emessi: `session_start/end`, `navigate`, `http_request`,
`http_response`, `http_error`, `auth_token_acquired`, `auth_failed`,
`vote`, `save`, `subscribe`, `submit`, `feed_loaded`, `comments_loaded`,
`cache_hit/miss`, `live_tile_updated`, `theme_changed`, `unhandled_exception`.

## API nell'app

```csharp
AppLog.I("nav", "navigate", "PostPage");
AppLog.Write(LogLevel.Debug, "net", "http_request", "GET /r/csharp/hot.json",
             AppLog.NewData("url", url));
AppLog.LogNavigation("PostPage", uri);        // helper
AppLog.LogNetwork("GET", url, 200, bytes, ms); // helper
AppLog.LogException("ui", ex);                 // helper con stack trace
```

## Lettura dei log — 3 modi

### 1. Log Reader desktop (WPF) — incluso nel progetto

`Windit.LogReader\bin\Release\Windit.LogReader.exe`

- **Apri cartella log**: apre una cartella esportata (vedi sotto) e carica
  tutti i `*.jsonl`/`*.log`;
- filtri per livello (Verbose→Critical), ricerca testo libera su messaggio,
  evento, categoria e dati;
- pannello dettagli con payload `data` e riga originale;
- **Esporta CSV** per analisi;
- gestione tolerante: le righe corrotte sono mostrate come categoria `raw`
  invece di essere scartate.

### 2. ISETool (estrazione diretta dall'Isolated Storage)

`isetool.exe` sta in `C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\`

```powershell
# telefono in tethering/USB con Windows Phone Power Tools o SDK 8.1
& isetool.exe ts xd 7C9E2A41-5D3B-4E7F-9A26-8B41C5D0E7A3 "C:\Temp\wp81_extract"
# i log sono in ...\IsolatedStore\logs\
```

### 3. Esportazione dal telefono (nessun cavo SDK)

Pagina **Impostazioni → Log** dell'app (`Views/LogViewerPage`):

- mostra gli ultimi 200 eventi in locale, con filtri per livello e testo;
- **esporta** (barra delle applicazioni): salva il file di log in
  `Pictures\SavedPictures` tramite `MediaLibrary` (API XNA nativa
  `Microsoft.Xna.Framework.MediaLibraryExtensions`) — leggibile via
  Zune/Esplora risorse senza ISETool;
- **riepilogo email** (menu): invia via `EmailComposeTask` un riepilogo con
  conteggi errori/warning della sessione selezionata;
- **elimina**: cancella il file di log selezionato.

## Log reader: nota sul parsing

`LogReader/LogParser.cs` condivide `MiniJson.cs` con l'app telefono
(compile-linked): stesso parser, nessuna dipendenza esterna. Il timestamp è
parsing robusto via `DateTimeStyles.RoundtripKind`; i campi mancanti hanno
fallback; le righe non-JSON finiscono in `RawLine` con categoria `raw`.