# Logging — schema and how to read the logs

## Where the app writes

The app writes **JSONL** logs (one JSON object per line) into the phone's
Isolated Storage, at the store root (WP Silverlight rejects path separators,
 so no sub-folder):

```
{IsolatedStorage}/log_20260101_120000_a1b2c3d4.jsonl      (current session)
{IsolatedStorage}/log_20251231_090000_9f8e7d6c.jsonl      (previous sessions)
```

Policy (`Logging/AppLog.cs`):

- one file per session, named `log_yyyyMMdd_HHmmss_<sessionid>[_pN].jsonl`;
- **rotation** at 256 KB: past the threshold the file is closed and a new one
  starts (`_pN` suffix) in the same session;
- **pruning** at 4 MB total: the oldest files are deleted;
- every entry is written with a short open/append/close cycle, so the log is
  always on disk and can be pulled with ISETool while the app runs;
- `app/session_start` and `app/session_end` (with the reason) events delimit
  every session.

## Line format

```json
{"ts":"2026-01-01T12:00:00.0000000Z","lvl":"Info","cat":"net","ev":"http_response",
 "msg":"HTTP 200","sid":"a1b2c3d4","seq":42,
 "data":{"method":"GET","url":"https://www.reddit.com/r/csharp/hot.json",
         "status":200,"ms":312,"bytes":48211}}
```

| Field | Type | Meaning |
|---|---|---|
| `ts` | ISO-8601 UTC string | timestamp |
| `lvl` | `Verbose/Debug/Info/Warn/Error/Critical` | level |
| `cat` | string | category: `app`, `nav`, `net`, `auth`, `ui`, `cache`, `tile`, `err` |
| `ev` | string | event name (snake_case) |
| `msg` | string | human-readable message |
| `sid` | string | session id |
| `seq` | int | monotonic counter per session |
| `data` | object | structured payload (optional) |

Main events emitted: `session_start/end`, `navigate`, `http_request`,
`http_response`, `http_error`, `auth_token_acquired`, `auth_failed`,
`vote`, `save`, `subscribe`, `submit`, `feed_loaded`, `comments_loaded`,
`cache_hit/miss`, `live_tile_updated`, `theme_changed`, `unhandled_exception`.

## API in the app

```csharp
AppLog.I("nav", "navigate", "PostPage");
AppLog.Write(LogLevel.Debug, "net", "http_request", "GET /r/csharp/hot.json",
             AppLog.NewData("url", url));
AppLog.LogNavigation("PostPage", uri);        // helper
AppLog.LogNetwork("GET", url, 200, bytes, ms); // helper
AppLog.LogException("ui", ex);                 // helper with stack trace
```

## Reading the logs — 3 ways

### 1. Desktop Log Reader (WPF) — included in the project

`Windit.LogReader\bin\Release\Windit.LogReader.exe`

- **Open log folder**: opens an exported folder (see below) and loads all
  `*.jsonl`/`*.log` files;
- filters by level (Verbose→Critical) and free-text search over message,
  event, category and data;
- detail panel with the `data` payload and the original line;
- **Export CSV** for analysis;
- tolerant parsing: corrupted lines are shown as the `raw` category instead of
  being dropped.

### 2. ISETool (direct extraction from Isolated Storage)

`ISETool.exe` lives in
`C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\IsolatedStorageExplorerTool\`

```powershell
# phone connected via USB, unlocked (developer device)
& ISETool.exe ts de {product-id-guid} "C:\Temp\wp81_extract"
# the logs are in ...\IsolatedStore\log_*.jsonl
```

Do not pull into a folder that is synced or scanned (for example
`AppData\Local\Temp`): those tools lock the files and ISETool fails with
"the file is being used by another process".

### 3. Export from the phone (no SDK cable)

The app's **Settings → Log** page (`Views/LogViewerPage`):

- shows the last 200 events locally, with level and text filters;
- **export** (app bar): saves the log file to `Pictures\SavedPictures` through
  `MediaLibrary` (the native XNA API
  `Microsoft.Xna.Framework.MediaLibraryExtensions`) — readable via
  Zune/File Explorer without ISETool;
- **email summary** (menu): sends a summary with the error/warning counts of
  the selected session via `EmailComposeTask`;
- **delete**: removes the selected log file.

## Log reader: parsing notes

`LogReader/LogParser.cs` shares `MiniJson.cs` with the phone app
(compile-linked): same parser, no external dependencies. Timestamps use
robust `DateTimeStyles.RoundtripKind` parsing; missing fields have fallbacks;
non-JSON lines land in `RawLine` with the `raw` category.