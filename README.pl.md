<p align="center">
  <img src="Windit/Assets/SquareTile150x150.png" width="128" alt="Ikona Windit">
</p>

<h1 align="center">Windit</h1>

<p align="center">
  <strong>Klient Reddit dla Windows Phone 8.1.</strong><br>
  Napisany ręcznie w C#/XAML Silverlight, z motywami, kolorami i typografią wyekstrahowanymi z oficjalnej aplikacji Reddit na Androida.
</p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.it.md">Italiano</a> · <strong>Polski</strong>
</p>

<p align="center">
  <a href="#funkcje">Funkcje</a> ·
  <a href="#instalacja">Instalacja</a> ·
  <a href="#użytkowanie">Użytkowanie</a> ·
  <a href="#języki">Języki</a> ·
  <a href="#logi">Logi</a> ·
  <a href="#problemy">Problemy</a>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Licencja MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20Phone%208.1-blue" alt="Platforma: Windows Phone 8.1">
  <img src="https://img.shields.io/badge/language-C%23%2FXAML-orange" alt="Język: C#/XAML">
  <img src="https://img.shields.io/badge/UI-it%20%C2%B7%20en%20%C2%B7%20pl-informational" alt="Interfejs: włoski, angielski, polski">
</p>

Windit to klient Reddit dla Windows Phone 8.1 Silverlight. To nie port: kod
jest napisany ręcznie w C#/XAML i korzysta z natywnych API telefonu
(ApplicationBar, kafelki na żywo, tombstoning, Isolated Storage). 7 motywów,
kolory i skala typograficzna pochodzą z oficjalnej aplikacji Reddit na
Androida, przekonwertowanych zasób po zasobie. Projekt jest bezpłatny, na
licencji MIT, bez pośredniczącego serwera: telefon rozmawia bezpośrednio z
reddit.com.

## Funkcje

| Funkcja | Android (oryginał) | Windit |
|---|---|---|
| Strumień home / popular / r/all | ✓ | ✓ (Best/Hot/New/Top/Rising + zakres czasu) |
| Posty: tekst, link, obrazy | ✓ | ✓ |
| Komentarze drzewiaste + odpowiedzi | ✓ | ✓ |
| Głosy w górę/w dół, zapisywanie | ✓ | ✓ |
| Wyszukiwanie postów/subredditów/użytkowników | ✓ | ✓ |
| Strona subredditu + subskrypcja | ✓ | ✓ |
| Strona użytkownika + historia | ✓ | ✓ |
| Dodawanie linków/tekstu | ✓ | ✓ |
| Logowanie (prawdziwe logowanie reddit, kod captcha z komputera) | ✓ | ✓ |
| 7 motywów (alienblue, night, midnight, mint, pony, trees, anonymous) | ✓ | ✓ |
| Fonty Windit Sans / Roboto | ✓ | ✓ |
| Natywny kafelek na żywo (ShellTile) | ✓ | ✓ |
| Szczegółowe logi do pliku (JSONL) | — | ✓ |
| Desktopowy czytnik logów | — | ✓ (WPF + ISETool) |

## Instalacja

Potrzebujesz Windowsa, Visual Studio 2013 (lub MSBuild 12.0) i Windows Phone
8.1 SDK: mostek WebKit (`Windit.WebKit`) używa toolsetu phone `v120_wp81`,
którego MSBuild 14 nie zawiera. Pełne komendy i wymagania: [docs/BUILD.md](docs/BUILD.md).

**Build**: wklej to do PowerShell, w katalogu głównym repo.

```
msbuild Windit.sln /p:Configuration=Release /p:Platform="Any CPU"
```

Powstają `Windit\Bin\Release\Windit_Release_AnyCPU.xap` (telefon) oraz
`Windit.LogReader\bin\Release\Windit.LogReader.exe` (desktop).

**Instalacja na telefonie** (urządzenie podłączone i odblokowane dla
deweloperów):

```
"C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\AppDeployCmd.exe" /installlaunch C:\sciezka\Windit_Release_AnyCPU.xap /targetdevice:de
```

Kafelek Windit pojawi się na ekranie startowym. Jeśli instalacja zakończy się
błędem 0x81030137, najpierw odinstaluj aplikację i zainstaluj ponownie:
`/uninstall`, potem `/installlaunch`.

<details>
<summary><strong>Wolisz instalować z Visual Studio?</strong> To też działa.</summary>
<br>

Otwórz `Windit.sln`, wybierz *Device* jako cel i naciśnij F5. Visual Studio
kompiluje, instaluje i uruchamia aplikację z podpiętym debuggerem; w oknie
wyjścia widać też mirror logów (`[WinditLog]`).

</details>

## Użytkowanie

### Jak się zalogować, krok po kroku

Hasło nigdy nie opuszcza telefonu: to aplikacja wysyła logowanie, dokładnie
jak strona reddit. Bez rejestracji aplikacji, bez client id. Na komputerze
potrzebny jest tylko jednorazowy *kod captcha*, bo skrypt reCAPTCHA Google
nie działa już w żadnej przeglądarce Windows Phone.

**Na komputerze**

1. Otwórz `tools/pc-login/index.html` w przeglądarce.
2. Kliknij link w kroku 1: otworzy się `reddit.com/robots.txt` w nowej karcie.
3. Wróć do przewodnika i naciśnij **Kopiuj skrypt**.
4. W karcie reddit naciśnij **F12** → *Console* → **Ctrl+V** → **Enter**:
   karta zamienia się w generator kodów Windit.
5. Naciśnij **Generuj** i rozwiąż weryfikację, jeśli się pojawi: kod pokaże
   się w polu poniżej.
6. Zapisz kod jako plik `.txt` (np. `windit_code.txt`): zaznacz go, kopiuj,
   wklej do Notatnika, *Zapisz jako*.

**W telefonie**

7. Skopiuj `windit_code.txt` do telefonu (kabel USB → folder pobranych albo
   karta SD).
8. Otwórz Windit → *zaloguj się* → **wczytaj kod z pliku** → wybierz plik:
   pole kodu wypełni się samo.
9. Wpisz nazwę użytkownika (lub e-mail) i hasło, naciśnij **zaloguj się** — w
   ciągu dwóch minut: kod jest jednorazowy.

Wskazówki:
- Kody wygasają po dwóch minutach i jednym użyciu: za każdym razem generuj
  nowy kod.
- Motywy zmieniasz w *ustawienia* → *motyw*: 7 nazw i kolory pochodzą z
  oryginalnej aplikacji na Androida.
- Systemowy przycisk wstecz działa jak w każdej aplikacji Silverlight: żadnych
  własnych gestów.

## Języki

Interfejs **automatycznie** podąża za językiem telefonu: włoski, angielski i
polski (`it`, `en`, `pl`). Ciągi znaków leżą w `Windit/Themes/Strings_it.xaml`,
`Strings_en.xaml`, `Strings_pl.xaml`; przy starcie aplikacja czyta
`CultureInfo.CurrentUICulture` i wczytuje właściwy słownik. Pozostałe języki
wpadają na angielski. Aby dodać nowy: skopiuj `Strings_en.xaml` do
`Strings_<jezyk>.xaml`, przetłumacz wartości i dodaj plik do `Windit.csproj`.

## Logi

Każde działanie użytkownika, wywołanie sieciowe, nawigacja, zmiana motywu i
błąd zapisywane są jako JSONL w Isolated Storage telefonu. Trzy sposoby
czytania:

```
test\SmokeTest.exe     # 27 asercji na JSON, markdown, parsowanie logów
```

- **W aplikacji**: strona *rejestry* z filtrem i eksportem (trafiają do
  Pictures\SavedPictures).
- **Z PC**: `Windit.LogReader.exe` wskazany na wypakowany katalog.
- **Zdalnie**: `ISETool.exe ts de {1B798ba3-dbdd-4ae5-9c0d-92f67f73a8ff} C:\katalog`
  (narzędzie dołączone do WP8.1 SDK).

Format i pełne komendy: [docs/LOGGING.md](docs/LOGGING.md).

## Problemy

<details>
<summary><strong>Strumień odpowiada "403 Forbidden"</strong></summary>
<br>

Reddit blokuje anonimowe wywołania API z wielu sieci (datacenter, VPN, a czasem
i domowych). To nie błąd aplikacji: zaloguj się swoim kontem (zobacz
*Użytkowanie*). Z kontem wywołania idą na `oauth.reddit.com` z tokenem i
działają.

</details>

<details>
<summary><strong>AppDeployCmd pisze "Sprawdź, czy ekran urządzenia jest odblokowany"</strong></summary>
<br>

Zdalna instalacja i uruchomienie wymagają włączonego telefonu z odblokowanym
ekranem. Odblokuj go i spróbuj ponownie albo dotknij kafelka Windit samodzielnie.

</details>

<details>
<summary><strong>Instalacja kończy się błędem 0x81030137</strong></summary>
<br>

To odmowa aktualizacji istniejącego pakietu. Odinstaluj aplikację
(`/uninstall`) i zainstaluj ponownie przez `/installlaunch`: w większości
przypadków to pomaga.

</details>

## Rozwój

```
Windit.sln                  rozwiązanie: aplikacja telefonu + czytnik logów
Windit/                     aplikacja WP8.1 Silverlight (produkuje .xap)
  Themes/                   7 motywów, Typography, ikony XAML, Strings_it/en/pl
  Views/                    strony Silverlight
  Net/                      HttpWebRequest + OAuth + API Reddit
  Logging/AppLog.cs         logi JSONL w Isolated Storage
Windit.LogReader/           desktopowy czytnik logów WPF (.NET 4.5)
tools/                      ekstrakcja zasobów z APK + kontrole
test/SmokeTest.cs           testy wspólnej logiki (27 asercji)
extracted/                  wynik ekstrakcji (EXTRACTION_REPORT.md)
docs/                       BUILD.md, LOGGING.md, FEATURES.md
```

Ekstrakcja zasobów z APK jest powtarzalna przez `tools/extract_assets.py`; 40
ikon jest zweryfikowanych pixel-perfect przez `tools/verify_paths.py`. Pełny
raport: [extracted/EXTRACTION_REPORT.md](extracted/EXTRACTION_REPORT.md).

## Warto wiedzieć

- Aplikacja używa tylko API telefonu: bez analityki, bez serwera pośrednika.
  Logi zostają w Isolated Storage, dopóki ich nie wyeksportujesz.
- Ikony wektorowe pochodzą z
  [Modern UI Icons](https://github.com/Templarian/WindowsIcons) (CC BY 3.0).
- Dołączony silnik WebKit, używany przez wbudowaną przeglądarkę, pochodzi z
  [MetroSurf](https://github.com/MetroSurf/MetroSurf) (`webkit.dll` +
  `wkwp.dll`, dostarczone bez zmian).
- "Windit" to jedyna marka widoczna w aplikacji; hosty `reddit.com` i `redd.it`
  pozostają, ponieważ to punkty końcowe API.

## Licencja

MIT, patrz [LICENSE](LICENSE). Modern UI Icons: CC BY 3.0
(Templarian/WindowsIcons). Silnik WebKit (`webkit.dll`, `wkwp.dll`,
`libEGL.dll`, `libGLESv2.dll`, `icudt77l.dat`, `cacert.pem`) pochodzi z
[MetroSurf](https://github.com/MetroSurf/MetroSurf): podziękowania dla MetroSurf
za przeglądarkę. Fonty z oryginalnego APK należą do ich właścicieli;
używa się ich tu tylko do badania layoutu.