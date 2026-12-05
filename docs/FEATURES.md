# Features and design

## Pages (10) — Windows Phone Silverlight patterns

| Page | File | Native controls used |
|---|---|---|
| Home (hub) | `MainPage.xaml` | **Pivot** (home / popular / search / profile), ApplicationBar, SystemTray |
| Post + comments | `PostPage.xaml` | no WebBrowser, threaded comment list, ApplicationBar (vote/save/share) |
| Community | `SubwinditPage.xaml` | feed + info + subscribe, ApplicationBar |
| Communities | `CommunitiesPage.xaml` | list of subscribed communities |
| User | `UserPage.xaml` | profile + post/comment history |
| Compose | `ComposePage.xaml` | link/text submit (native TextBoxes) |
| Settings | `SettingsPage.xaml` | ListBox + ToggleSwitch-like, theme picker |
| Log | `LogViewerPage.xaml` | list + filters + ApplicationBar (export/summary/delete) |
| Login | `LoginPage.xaml` | native **WebKit** web view + password form |
| External browser | `WebPage.xaml` | native **WebBrowser** + WebBrowserTask |

## Native Silverlight design elements used

- `PhoneApplicationPage` + `Pivot` + `ApplicationBar` (white 62×62 icons,
  the Windows Phone `appbar_*.png` convention);
- native `SystemTray` with a **ProgressIndicator** for loading
  (`Util/NativeChrome.cs`), colours synced with the active theme;
- **ShellTile / StandardTileData** (`Util/LiveTile.cs`): Flip live tile with
  the new-post count;
- `WebBrowser`, `WebBrowserTask`, `EmailComposeTask`, `ShareMediaTask` — the
  phone's native task choosers;
- `NavigationService.Navigate` navigation + query strings for parameters;
- vote state with `INotifyPropertyChanged` on the models (light MVVM binding);
- typography and spacing from the design extracted from the APK
  (`Themes/Typography.xaml`) with scale applied through a converter
  (`FontScaleConverter`).

## Theme system (7 themes from the Android app)

`Themes/Theme_<name>.xaml` + `ThemeManager` with runtime ResourceDictionary
swapping:

- **alienblue** (default, light), **night**, **midnight** (dark),
  **mint**, **pony**, **trees** (light, colourful), **anonymousbrowsing**
  (dark);
- 26 tokens per theme: `Canvas`, `Tone1-8`, `Primary`, `Secondary`, `Upvote`,
  `Downvote`, `Positive`, `Negative`, `Caution`, `Danger`, `Moderator`, `Live`,
  `Coins`, `Self`, `Highlight`, `Nsfw`, `Online`, `Offline`, `Admin`;
- every page uses the brushes (`{StaticResource CanvasBrush}` etc.), so theme
  changes apply immediately, even at runtime (Settings → Theme).

## Extracted typography

`Themes/Typography.xaml`: Display/Large/Title/Headline/Body/Caption/Micro with
the Regular/SemiBold/Bold/ExtraBold weights of the **Reddit Sans** extracted
from the APK's `res/font/` + **Roboto**; fonts included as project `Content`
and referenced with `FontFamily="/Assets/Fonts/…#Reddit Sans"`.

## Icons

762 vector icons extracted from `res/drawable` (Android VectorDrawable) and
converted to XAML geometry (`System.Windows.Media.PathGeometry`, SVG arcs →
cubic Béziers): `extracted/icons/*.png` (previews),
`extracted/geometry.json` + `Windit/Themes/Icons/*.xaml` (reusable `Path`
ResourceDictionaries). 40 icons verified pixel-perfect against the Android
sources (`tools/verify_paths.py`, diff 0.0000%). 12 ApplicationBar icons
generated as 62×62 PNGs (the WP convention).

## Reddit APIs used (`Net/WinditApi.cs`)

- feeds: `/best`, `/r/<sub>/hot|new|top|rising`, `/r/all`, with `after` for
  paging and the `t=hour|day|week|month|year|all` filter;
- post + comments: `/comments/<id36>.json` (recursive reply tree);
- search: `/search/subreddits`, `/search`, `/user/<name>/about|submitted|comments`;
- actions: `/api/vote`, `/api/save`, `/api/subscribe`, `/api/compose`,
  `/api/comment`;
- OAuth: `https://www.reddit.com/api/v1/access_token` with the
  `installed_client` grant (anonymous) and `authorization_code` (login),
  refresh token, mandatory User-Agent, no `X-Reddit-Beta` headers.

## Logging

Every user action, network call, navigation, cache hit/miss, unhandled error
and theme change is traced as JSONL in Isolated Storage — see
`docs/LOGGING.md` for the schema and how to read it.

## Native Windows Phone 8.1 Silverlight APIs used

- **Native chrome**: `PhoneApplicationPage`, `ApplicationBar` (white 76×76
  icon buttons + menu), `SystemTray` + `ProgressIndicator`, `Pivot`
- **Navigation**: `NavigationService`, `NavigationContext.QueryString`,
  `OnNavigatedTo/From` overrides, hardware Back handling
- **Lifecycle**: `PhoneApplicationService` (Launching/Activated/Deactivated/
  Closing), **tombstoning** with `PhoneApplicationService.State` (pivot index +
  search text saved/restored), Fast App Resume (`ActivationPolicy`)
- **Tiles and notifications**: `ShellTile`/`StandardTileData` (front-page live
  tile), `ShellToast` (new posts in the feed since the last visit)
- **Native tasks**: `WebBrowserTask`, `EmailComposeTask`, `SmsComposeTask`,
  `ShareLinkTask`, `ShareStatusTask`, `MarketplaceReviewTask`
- **Media**: `MediaLibrary.SavePicture` (export logs to the photo roll)
- **Networking**: `HttpWebRequest`,
  `DeviceNetworkInformation.NetworkAvailabilityChanged`, the
  `NetworkInterface.GetIsNetworkAvailable()` guard
- **Native UX**: `InputScope` (Search/Url on TextBoxes), `VibrateController`
  (vote feedback), `IsolatedStorageSettings`, `MessageBox`