# Funzionalità e design

## Pagine (10) — pattern Windows Phone Silverlight

| Pagina | File | Controlli nativi usati |
|---|---|---|
| Home (hub) | `MainPage.xaml` | **Pivot** (home / popular / cerca / profilo), ApplicationBar, SystemTray |
| Post + commenti | `PostPage.xaml` | WebBrowser-free, lista commenti ad albero, ApplicationBar (vote/save/share) |
| Subreddit | `SubredditPage.xaml` | feed + info + subscribe, ApplicationBar |
| Comunità | `CommunitiesPage.xaml` | lista subreddit abbonati |
| Utente | `UserPage.xaml` | profilo + storico post/commenti |
| Compose | `ComposePage.xaml` | submit link/testo (TextBox nativi) |
| Impostazioni | `SettingsPage.xaml` | ListBox + ToggleSwitch-like, scelta tema |
| Log | `LogViewerPage.xaml` | lista + filtri + ApplicationBar (esporta/riepilogo/elimina) |
| Login OAuth | `LoginPage.xaml` | **WebBrowser** nativo + Navigated interception |
| Browser esterno | `WebPage.xaml` | **WebBrowser** nativo + WebBrowserTask |

## Elementi di design Silverlight nativi usati

- `PhoneApplicationPage` + `Pivot` + `ApplicationBar` (icone 62×62 bianche,
  convenzione `appbar_*.png` di Windows Phone);
- `SystemTray` nativa con **ProgressIndicator** per i caricamenti
  (`Util/NativeChrome.cs`), colori sincronizzati col tema attivo;
- **ShellTile / StandardTileData** (`Util/LiveTile.cs`): live tile Flip con
  conteggio nuovi post;
- `WebBrowser`, `WebBrowserTask`, `EmailComposeTask`, `ShareMediaTask` — i
  task chooser nativi del telefono;
- navigazione `NavigationService.Navigate` + query string per parametri;
- stato di voto con `INotifyPropertyChanged` sui modelli (binding MVVM-lite);
- tipografia e spaziature dal design estratto dell'APK (`Themes/Typography.xaml`)
  con scala applicata via converter (`FontScaleConverter`).

## Sistema temi (7 temi dall'APK Android)

`Themes/Theme_<nome>.xaml` + `ThemeManager` con swap a runtime della
ResourceDictionary:

- **alienblue** (default, chiaro), **night**, **midnight** (scuri),
  **mint**, **pony**, **trees** (chiari colorati), **anonymousbrowsing** (scuro);
- 26 token per tema: `Canvas`, `Tone1-8`, `Primary`, `Secondary`, `Upvote`,
  `Downvote`, `Positive`, `Negative`, `Caution`, `Danger`, `Moderator`, `Live`,
  `Coins`, `Self`, `Highlight`, `Nsfw`, `Online`, `Offline`, `Admin`;
- i brush sono usati da tutte le pagine (`{StaticResource CanvasBrush}` ecc.),
  quindi il cambio tema è immediato anche a runtime (Impostazioni → Tema).

## Tipografia estratta

`Themes/Typography.xaml`: Display/Large/Title/Headline/Body/Caption/Micro con
pesi Regular/SemiBold/Bold/ExtraBold del **Reddit Sans** estratto da
`res/font/` dell'APK + **Roboto**; font inclusi come `Content` del progetto e
referenziati via `FontFamily="/Assets/Fonts/…#Reddit Sans"`.

## Icone

762 icone vettoriali estratte da `res/drawable` (Android VectorDrawable) e
convertite in geometrie XAML (`System.Windows.Media.PathGeometry`, archi SVG
→ cubiche di Bézier): `extracted/icons/*.png` (anteprime),
`extracted/geometry.json` + `Windit/Themes/Icons/*.xaml`
(ResourceDictionary `Path` riusabili). 40 icone verificate pixel-perfect
contro le sorgenti Android (`tools/verify_paths.py`, diff 0.0000%).
12 icone ApplicationBar generate come PNG 62×62 (convenzione WP).

## API Reddit usate (`Net/RedditApi.cs`)

- feed: `/best`, `/r/<sub>/hot|new|top|rising`, `/r/all`, con `after` per le
  pagine successive e filtro `t=hour|day|week|month|year|all`;
- post + commenti: `/comments/<id36>.json` (albero risposte ricorsivo);
- cerca: `/search/subreddits`, `/search`, `/user/<name>/about|submitted|comments`;
- azioni: `/api/vote`, `/api/save`, `/api/subscribe`, `/api/compose`,
  `/api/comment`;
- OAuth: `https://www.reddit.com/api/v1/access_token` con grant
  `installed_client` (anonimo) e `authorization_code` (login), refresh token,
  User-Agent obbligatorio, header `X-Reddit-Beta` non necessari.

## Logging

Ogni azione dell'utente, chiamata di rete, navigazione, cache hit/miss,
errore non gestito e cambio tema viene tracciato in JSONL nell'Isolated
Storage — vedi `docs/LOGGING.md` per schema e lettura.
## API native Windows Phone 8.1 Silverlight utilizzate

- **Chrome nativo**: `PhoneApplicationPage`, `ApplicationBar` (iconbutton
  76×76 bianche + menu), `SystemTray` + `ProgressIndicator`, `Pivot`
- **Navigazione**: `NavigationService`, `NavigationContext.QueryString`,
  override `OnNavigatedTo/From`, gestione Back hardware
- **Lifecycle**: `PhoneApplicationService` (Launching/Activated/Deactivated/
  Closing), **tombstoning** con `PhoneApplicationService.State` (indice pivot
  + testo ricerca salvati/ripristinati), Fast App Resume (`ActivationPolicy`)
- **Tiles e notifiche**: `ShellTile`/`StandardTileData` (live tile front
  page), `ShellToast` (nuovi post nel feed rispetto alla visita precedente)
- **Task nativi**: `WebBrowserTask`, `EmailComposeTask`, `SmsComposeTask`,
  `ShareLinkTask`, `ShareStatusTask`, `MarketplaceReviewTask`
- **Media**: `MediaLibrary.SavePicture` (export registri in foto)
- **Rete**: `HttpWebRequest`, `DeviceNetworkInformation.NetworkAvailabilityChanged`,
  guardia `NetworkInterface.GetIsNetworkAvailable()`
- **UX nativa**: `InputScope` (Search/Url sulle TextBox), `VibrateController`
  (feedback al voto), `IsolatedStorageSettings`, `MessageBox`
