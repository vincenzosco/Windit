<p align="center">
  <img src="Windit/Assets/SquareTile150x150.png" width="128" alt="Icona di Windit">
</p>

<h1 align="center">Windit</h1>

<p align="center">
  <strong>Client Reddit per Windows Phone 8.1.</strong><br>
  Scritto a mano in C#/XAML Silverlight, con i temi, i colori e la tipografia estratti dall'app Android ufficiale.
</p>

<p align="center">
  <a href="README.md">English</a> · <strong>Italiano</strong> · <a href="README.pl.md">Polski</a>
</p>

<p align="center">
  <a href="#funzionalità">Funzionalità</a> ·
  <a href="#installa">Installa</a> ·
  <a href="#usala">Usala</a> ·
  <a href="#lingue">Lingue</a> ·
  <a href="#log">Log</a> ·
  <a href="#problemi">Problemi</a>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Licenza MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20Phone%208.1-blue" alt="Piattaforma: Windows Phone 8.1">
  <img src="https://img.shields.io/badge/language-C%23%2FXAML-orange" alt="Linguaggio: C#/XAML">
  <img src="https://img.shields.io/badge/UI-it%20%C2%B7%20en%20%C2%B7%20pl-informational" alt="Interfaccia: italiano, inglese, polacco">
</p>

Windit è un client Reddit per Windows Phone 8.1 Silverlight. Non è un porting:
il codice è scritto a mano in C#/XAML e usa le API native del telefono
(ApplicationBar, live tile, tombstoning, Isolated Storage). I 7 temi, i colori
e la scala tipografica vengono dall'app Android ufficiale di Reddit, convertiti
risorsa per risorsa. Il progetto è gratuito, con licenza MIT, e non ha server
intermedi: il telefono parla direttamente con reddit.com.

## Funzionalità

| Funzione | Android (originale) | Windit |
|---|---|---|
| Feed home / popular / r/all | ✓ | ✓ (Best/Hot/New/Top/Rising + intervallo) |
| Post: testo, link, immagini | ✓ | ✓ |
| Commenti ad albero + risposte | ✓ | ✓ |
| Vote up/down, save | ✓ | ✓ |
| Ricerca post/subreddit/utenti | ✓ | ✓ |
| Pagina subreddit + subscribe | ✓ | ✓ |
| Pagina utente + storico | ✓ | ✓ |
| Submit link/testo | ✓ | ✓ |
| Login (login reddit reale, codice captcha dal PC) | ✓ | ✓ |
| 7 temi (alienblue, night, midnight, mint, pony, trees, anonymous) | ✓ | ✓ |
| Font Windit Sans / Roboto | ✓ | ✓ |
| Live tile nativa (ShellTile) | ✓ | ✓ |
| Log dettagliati su file (JSONL) | — | ✓ |
| Log reader desktop | — | ✓ (WPF + ISETool) |

## Installa

Servono Windows, Visual Studio 2013 (o MSBuild 12.0) e il Windows Phone 8.1
SDK: il ponte WebKit (`Windit.WebKit`) usa il toolset phone `v120_wp81`, che
MSBuild 14 non include. Comandi completi e requisiti: [docs/BUILD.md](docs/BUILD.md).

**Build**: incolla questo in PowerShell, dalla root del repo.

```
msbuild Windit.sln /p:Configuration=Release /p:Platform="Any CPU"
```

Vengono prodotti `Windit\Bin\Release\Windit_Release_AnyCPU.xap` (telefono) e
`Windit.LogReader\bin\Release\Windit.LogReader.exe` (desktop).

**Deploy sul telefono** (dispositivo collegato, sbloccato per lo sviluppo):

```
"C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\AppDeployCmd.exe" /installlaunch C:\percorso\Windit_Release_AnyCPU.xap /targetdevice:de
```

Vedrai comparire l'icona di Windit nella Start. Se l'installazione fallisce
con l'errore 0x81030137, disinstalla prima l'app e reinstalla: `/uninstall`
seguito da `/installlaunch`.

<details>
<summary><strong>Vuoi deployarlo da Visual Studio?</strong> Funziona anche così.</summary>
<br>

Apri `Windit.sln`, seleziona *Device* come destinazione e premi F5. Visual
Studio compila, installa e avvia l'app con il debugger attaccato: l'output
mostra anche il mirror dei log (`[WinditLog]`).

</details>

## Usala

### Come accedere, passo dopo passo

La password non lascia mai il telefono: è l'app a inviare il login,
esattamente come fa il sito di reddit. Nessuna registrazione dell'app,
nessun client id. Al PC serve solo un *codice captcha* monouso, perché lo
script reCAPTCHA di Google non gira più su nessun motore dei Windows Phone.

**Sul PC**

1. Apri `tools/pc-login/index.html` in un browser.
2. Clicca il link al passo 1: si apre `reddit.com/robots.txt` in una nuova
   scheda.
3. Torna alla guida e premi **Copia lo script**.
4. Nella scheda reddit premi **F12** → *Console* → **Ctrl+V** → **Invio**: la
   scheda diventa il generatore di codici di Windit.
5. Premi **Genera** e risolvi la verifica se compare: il codice appare nella
   casella qui sotto.
6. Salva il codice come file `.txt` (es. `windit_code.txt`): selezionalo,
   copia, incolla in Blocco note, *Salva con nome*.

**Sul telefono**

7. Copia `windit_code.txt` sul telefono (cavo USB → cartella Download, oppure
   scheda SD).
8. Apri Windit → *accedi* → **carica codice dal file** → scegli il file: la
   casella del codice si riempie da sola.
9. Digita username (o email) e password e premi **accedi** — entro due
   minuti: i codici scadono dopo un solo uso.

Consigli:
- I codici scadono dopo due minuti e un solo uso: genera un codice fresco ogni
  volta.
- I temi si cambiano in *impostazioni* → *tema*: i 7 nomi e i colori sono quelli
  dell'app Android originale.
- Il tasto indietro di sistema naviga tra le pagine come in ogni app
  Silverlight: niente gesti custom.

## Lingue

L'interfaccia segue **automaticamente** la lingua impostata sul telefono:
italiano, inglese e polacco (`it`, `en`, `pl`). Le stringhe stanno in
`Windit/Themes/Strings_it.xaml`, `Strings_en.xaml`, `Strings_pl.xaml`; al boot
l'app legge `CultureInfo.CurrentUICulture` e carica il dizionario giusto. Le
lingue non supportate cadono sull'inglese. Per aggiungerne una: copia
`Strings_en.xaml` in `Strings_<lingua>.xaml`, traduci i valori e aggiungi il
file a `Windit.csproj`.

## Log

Ogni azione dell'utente, chiamata di rete, navigazione, cambio tema ed errore
viene scritto in JSONL nell'Isolated Storage del telefono. Tre modi per
leggerli:

```
test\SmokeTest.exe     # 27 assert su JSON, markdown, parsing log
```

- **In app**: pagina *registri* con filtro ed export (finiscono in
  Pictures\SavedPictures).
- **Dal PC**: `Windit.LogReader.exe` puntato su una cartella estratta.
- **Da remoto**: `ISETool.exe ts de {1B798ba3-dbdd-4ae5-9c0d-92f67f73a8ff} C:\cartella`
  (strumento incluso nel WP8.1 SDK).

Schema del formato e comandi completi: [docs/LOGGING.md](docs/LOGGING.md).

## Problemi

<details>
<summary><strong>Il feed risponde "403 Forbidden"</strong></summary>
<br>

Reddit blocca le chiamate API anonime da molte reti (datacenter, VPN e a volte
anche reti domestiche). Non è un bug dell'app: accedi col tuo account (vedi
*Usala*). Con l'account attivo le chiamate vanno su `oauth.reddit.com` con
token e funzionano.

</details>

<details>
<summary><strong>AppDeployCmd dice "Verificare che lo schermo del dispositivo sia sbloccato"</strong></summary>
<br>

Per installare o avviare da remoto il telefono deve essere acceso con lo
schermo sbloccato. Sbloccalo e ripeti, oppure tocca l'icona di Windit a mano
dalla Start.

</details>

<details>
<summary><strong>L'installazione fallisce con errore 0x81030137</strong></summary>
<br>

È il rifiuto dell'update su un pacchetto già presente. Disinstalla l'app
(`/uninstall`) e reinstalla con `/installlaunch`: nella maggior parte dei casi
si risolve così.

</details>

## Sviluppo

```
Windit.sln                  soluzione: app telefono + log reader
Windit/                     app WP8.1 Silverlight (produce il .xap)
  Themes/                   7 temi, Typography, icone XAML, Strings_it/en/pl
  Views/                    pagine Silverlight
  Net/                      HttpWebRequest + OAuth + API Reddit
  Logging/AppLog.cs         log JSONL in Isolated Storage
Windit.LogReader/           log reader desktop WPF (.NET 4.5)
tools/                      estrazione asset dall'APK + verifiche
test/SmokeTest.cs           test della logica condivisa (27 assert)
extracted/                  output estrazione (EXTRACTION_REPORT.md)
docs/                       BUILD.md, LOGGING.md, FEATURES.md
```

L'estrazione degli asset dall'APK è riproducibile con
`tools/extract_assets.py`; 40 icone sono verificate pixel-perfect da
`tools/verify_paths.py`. Report completo:
[extracted/EXTRACTION_REPORT.md](extracted/EXTRACTION_REPORT.md).

## Good to know

- L'app usa solo le API del telefono: nessun analytics, nessun server
  intermediario. I log restano nell'Isolated Storage finché non li esporti.
- Le icone vettoriali arrivano da
  [Modern UI Icons](https://github.com/Templarian/WindowsIcons) (CC BY 3.0).
- Il motore WebKit incluso, usato dal browser integrato, arriva da
  [MetroSurf](https://github.com/MetroSurf/MetroSurf) (`webkit.dll` +
  `wkwp.dll`, inclusi così come sono).
- Il nome "Windit" è l'unico marchio in app; gli host `reddit.com` e `redd.it`
  restano perché sono quelli delle API.

## Licenza

MIT, vedi [LICENSE](LICENSE). Le icone Modern UI Icons sono CC BY 3.0
(Templarian/WindowsIcons). Il motore WebKit (`webkit.dll`, `wkwp.dll`,
`libEGL.dll`, `libGLESv2.dll`, `icudt77l.dat`, `cacert.pem`) proviene da
[MetroSurf](https://github.com/MetroSurf/MetroSurf): crediti a MetroSurf per il
browser. I font nell'APK originale restano dei rispettivi
titolari: qui servono solo per lo studio del layout.