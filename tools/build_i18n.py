# -*- coding: utf-8 -*-
"""Windit i18n: build Strings_it/en/pl.xaml, replace UI literals in XAML and
C# with resource lookups, add the L10n helper and wire the language selection
in App.xaml.cs (follows the phone language automatically)."""
import os
import re
import json

ROOT = r"C:\Users\Vincenzo\Documents\Windit\Windit"

# slug, it, en, pl  -- key = "str_" + slug
T = [
    ("app_name", "Windit", "Windit", "Windit"),
    ("loading_long", "Caricamento in corso…", "Loading…", "Ładowanie…"),
    ("loading", "Caricamento…", "Loading…", "Ładowanie…"),
    ("need_community_title", "Community e titolo sono obbligatori.", "Community and title are required.", "Społeczność i tytuł są wymagane."),
    ("creds_saved", "Credenziali salvate. Ora puoi accedere dal profilo.", "Credentials saved. You can now sign in from the profile.", "Dane logowania zapisane. Możesz się teraz zalogować z profilu."),
    ("themes_info", "I 7 temi sono estratti dall'app Windit Android (res/values/colors.xml).", "The 7 themes come from the Windit Android app (res/values/colors.xml).", "7 motywów pochodzi z aplikacji Windit na Androida (res/values/colors.xml)."),
    ("client_id_required", "Il client id non può essere vuoto.", "The client id cannot be empty.", "Client id nie może być puste."),
    ("url_invalid_hint", "Inserisci un URL valido (http:// o https://).", "Enter a valid URL (http:// or https://).", "Podaj poprawny adres URL (http:// lub https://)."),
    ("sent", "Inviato.", "Sent.", "Wysłano."),
    ("sending", "Invio in corso…", "Sending…", "Wysyłanie…"),
    ("submit_failed", "Invio non riuscito. Controlla la connessione e i permessi dell'app OAuth.", "Submit failed. Check the connection and the OAuth app permissions.", "Wysyłanie nieudane. Sprawdź połączenie i uprawnienia aplikacji OAuth."),
    ("no_url", "Nessun URL specificato.", "No URL given.", "Nie podano adresu URL."),
    ("logs_info", "Ogni sessione scrive un file JSONL in logs/. Il programma LogReader (desktop) e la pagina 'registri' li leggono.", "Each session writes a JSONL file in logs/. The LogReader desktop app and the logs page read them.", "Każda sesja zapisuje plik JSONL w logs/. Odczytuje je program LogReader (desktop) i strona „rejestry”."),
    ("login_required_post", "Per pubblicare devi accedere con il tuo account Windit.", "You must sign in with your Windit account to post.", "Aby publikować, zaloguj się na konto Windit."),
    ("logs_deleted", "Registri eliminati.", "Logs deleted.", "Rejestry usunięte."),
    ("bootstrap_failed", "Resource bootstrap failed:\n", "Resource bootstrap failed:\n", "Błąd zasobów bootstrap:\n"),
    ("url_invalid", "URL non valido.", "Invalid URL.", "Nieprawidłowy adres URL."),
    ("about_text", "Windit 1.0 - client Windit per Windows Phone 8.1 Silverlight.\nTemi, icone e tipografia estratti dall'app Windit Android 2026.48.1 (apktool).\nLe icone sono geometrie XAML derivate dai VectorDrawable originali; i font Windit Sans sono inclusi come risorse dell'app.\nProgetto di studio: non affiliato a Windit Inc.", "Windit 1.0 - Windit client for Windows Phone 8.1 Silverlight.\nThemes, icons and typography extracted from the Windit Android app 2026.48.1 (apktool).\nIcons are XAML geometry derived from the original VectorDrawables; the Windit Sans fonts are included as app assets.\nStudy project: not affiliated with Windit Inc.", "Windit 1.0 - klient Windit dla Windows Phone 8.1 Silverlight.\nMotywy, ikony i typografia wyodrębnione z aplikacji Windit na Androida 2026.48.1 (apktool).\nIkony to geometria XAML wyprowadzona z oryginalnych VectorDrawable; czcionki Windit Sans są dołączone jako zasoby aplikacji.\nProjekt edukacyjny: niepowiązany z Windit Inc."),
    ("share_status", "Windit per Windows Phone", "Windit for Windows Phone", "Windit dla Windows Phone"),
    ("xaml_parse_failed", "XAML parse failed:\n", "XAML parse failed:\n", "Błąd parsowania XAML:\n"),
    ("sign_in", "accedi", "sign in", "zaloguj się"),
    ("account", "account", "account", "konto"),
    ("account_oauth", "account Windit (OAuth)", "Windit account (OAuth)", "Konto Windit (OAuth)"),
    ("refresh", "aggiorna", "refresh", "odśwież"),
    ("open_links_in_app", "apri i link dentro l'app", "open links in the app", "otwieraj linki w aplikacji"),
    ("open_in_browser", "apri nel browser", "open in browser", "otwórz w przeglądarce"),
    ("open_logs", "apri registri", "open logs", "otwórz rejestry"),
    ("system_browser", "browser di sistema", "system browser", "przeglądarka systemowa"),
    ("search_btn", "cerca", "search", "szukaj"),
    ("client_id_hint", "client id dell'app &quot;installed app&quot; registrata su reddit.com/prefs/apps", "client id of the \"installed app\" registered at reddit.com/prefs/apps", "client id aplikacji „installed app” zarejestrowanej na reddit.com/prefs/apps"),
    ("link_url", "collegamento (URL)", "link (URL)", "link (URL)"),
    ("community", "community", "community", "społeczność"),
    ("community_hint", "community (es. askwindit)", "community (e.g. askwindit)", "społeczność (np. askwindit)"),
    ("behavior", "comportamento", "behavior", "zachowanie"),
    ("share", "condividi", "share", "udostępnij"),
    ("share_windit", "condividi Windit", "share Windit", "udostępnij Windit"),
    ("share_post_text", "condividi testo del post", "share post text", "udostępnij tekst posta"),
    ("share_sms", "condividi via sms", "share via SMS", "udostępnij przez SMS"),
    ("adult_content", "contenuti per adulti", "adult content", "treści dla dorosłych"),
    ("text_size", "dimensione testo", "text size", "rozmiar tekstu"),
    ("delete", "elimina", "delete", "usuń"),
    ("delete_logs", "elimina registri", "delete logs", "usuń rejestry"),
    ("sign_out", "esci dall'account", "sign out", "wyloguj się"),
    ("export", "esporta", "export", "eksportuj"),
    ("export_email", "esporta riepilogo via email", "export summary via email", "wyślij podsumowanie e-mailem"),
    ("filter", "filtra", "filter", "filtruj"),
    ("home", "home", "home", "główna"),
    ("your_comment", "il tuo commento", "your comment", "twój komentarz"),
    ("settings", "impostazioni", "settings", "ustawienia"),
    ("about", "informazioni", "about", "informacje"),
    ("send", "invia", "send", "wyślij"),
    ("detail_level", "livello di dettaglio", "detail level", "poziom szczegółów"),
    ("level_error", "livello: error+", "level: error+", "poziom: error+"),
    ("level_info", "livello: info+", "level: info+", "poziom: info+"),
    ("level_all", "livello: tutti", "level: all", "poziom: wszystkie"),
    ("level_warn", "livello: warn+", "level: warn+", "poziom: warn+"),
    ("show_thumbs", "mostra anteprime immagine", "show image previews", "pokaż miniatury obrazów"),
    ("show_warn", "mostra con avviso", "show with warning", "pokaż z ostrzeżeniem"),
    ("show_always", "mostra sempre", "always show", "zawsze pokazuj"),
    ("hide", "nascondi", "hide", "ukryj"),
    ("new_post", "nuovo post", "new post", "nowy post"),
    ("popular", "popular", "popular", "popularne"),
    ("profile", "profile", "profile", "profil"),
    ("redirect_uri", "redirect uri registrata", "registered redirect uri", "zarejestrowany redirect uri"),
    ("logs", "registri", "logs", "rejestry"),
    ("logs_log", "registri (log)", "logs", "rejestry (logi)"),
    ("logs_detailed", "registri dettagliati (isolated storage)", "detailed logs (isolated storage)", "szczegółowe rejestry (isolated storage)"),
    ("email_summary", "riepilogo email", "email summary", "podsumowanie e-mail"),
    ("reply", "rispondi", "reply", "odpowiedz"),
    ("save_credentials", "salva credenziali", "save credentials", "zapisz dane logowania"),
    ("save_continue", "salva e continua", "save and continue", "zapisz i kontynuuj"),
    ("search", "search", "search", "szukaj"),
    ("follow", "segui", "follow", "obserwuj"),
    ("vote_up", "Vota su", "Upvote", "W górę"),
    ("vote_down", "Vota giù", "Downvote", "W dół"),
    ("search_unavailable", "Ricerca temporaneamente non disponibile. Controlla la connessione e riprova.", "Search is temporarily unavailable. Check your connection and try again.", "Wyszukiwanie jest tymczasowo niedostępne. Sprawdź połączenie i spróbuj ponownie."),
    ("sessions", "sessioni", "sessions", "sesje"),
    ("clear_cache", "svuota cache", "clear cache", "wyczyść pamięć podręczną"),
    ("theme", "tema", "theme", "motyw"),
    ("text", "testo", "text", "tekst"),
    ("post_type", "tipo di post", "post type", "typ posta"),
    ("title", "titolo", "title", "tytuł"),
    ("top_today", "top - oggi", "top - today", "top - dziś"),
    ("top_all", "top - sempre", "top - all time", "top - wszech czasów"),
    ("top_week", "top - settimana", "top - week", "top - tydzień"),
    ("rate_windit", "valuta Windit", "rate Windit", "oceń Windit"),
    ("log_entries", "voci del registro", "log entries", "wpisy rejestru"),
    ("logs_title", "Registri", "Logs", "Rejestry"),
    # composite (already referenced from code)
    ("karma_account", "karma {0}  ·  account da {1}", "karma {0}  ·  account since {1}", "karma {0}  ·  konto od {1}"),
    ("karma_full", "karma {0}  ·  link {1}  ·  commenti {2}  ·  account da {3}", "karma {0}  ·  link {1}  ·  comments {2}  ·  account since {3}", "karma {0}  ·  linki {1}  ·  komentarze {2}  ·  konto od {3}"),
    ("oauth_intro", "Per accedere serve il client id di un'app \"installed app\" registrata su reddit.com/prefs/apps. Inseriscilo qui sotto (il redirect uri registrato deve corrispondere a quello nelle impostazioni).",
     "To sign in you need the client id of an \"installed app\" registered at reddit.com/prefs/apps. Enter it below (the registered redirect uri must match the one in settings).",
     "Aby się zalogować, potrzebujesz client id aplikacji typu \"installed app\" zarejestrowanej na reddit.com/prefs/apps. Wpisz je poniżej (zarejestrowany redirect uri musi zgadzać się z ustawieniami)."),
    # password login (same reddit auth servers as the official Android app)
    ("login_intro", "Accedi con username/email e password: nessun token da creare.", "Sign in with username/email and password: no tokens to create.", "Zaloguj się nazwą użytkownika/adresem e-mail i hasłem: bez tworzenia tokenów."),
    ("login_code_label", "Codice captcha dal PC", "Captcha code from the PC", "Kod captcha z komputera"),
    ("login_code_hint", "Sul PC apri tools/pc-login/index.html e genera il codice; salvalo come file .txt e copialo sul telefono (es. nei Download). Poi premi \"Carica codice dal file\" e infine accedi. Le credenziali restano nel telefono.", "On the PC open tools/pc-login/index.html and generate the code; save it as a .txt file and copy it to the phone (e.g. into Downloads). Then tap \"Load code from file\" and sign in. The credentials stay on the phone.", "Na komputerze otworz tools/pc-login/index.html i wygeneruj kod; zapisz go jako plik .txt i skopiuj na telefon (np. do Pobranych). Nacisnij \"Wczytaj kod z pliku\" i zaloguj sie. Dane logowania zostaja w telefonie."),
    ("login_code_missing", "Carica il codice dal file .txt generato sul PC.", "Load the code from the .txt file generated on the PC.", "Wczytaj kod z pliku .txt wygenerowanego na komputerze."),
    ("login_load_file", "Carica codice dal file", "Load code from file", "Wczytaj kod z pliku"),
    ("login_no_file", "Nessun file .txt trovato sul telefono. Copia il file .txt del codice sul telefono (es. nei Download) e riprova.", "No .txt file found on the phone. Copy the code .txt file onto the phone (e.g. into Downloads) and try again.", "Nie znaleziono pliku .txt na telefonie. Skopiuj plik .txt z kodem na telefon (np. do Pobranych) i sprubuj ponownie."),
    ("login_user_label", "nome utente o e-mail", "username or e-mail", "nazwa użytkownika lub e-mail"),
    ("login_pass_label", "password", "password", "hasło"),
    ("login_button", "accedi", "sign in", "zaloguj się"),
    ("profile_hint", "Accedi per votare, salvare, commentare e pubblicare. Genera il codice sul PC con tools/pc-login, salvalo come file .txt sul telefono e premi «carica codice dal file».", "Sign in to vote, save, comment and post. On the PC generate the code with tools/pc-login, save it as a .txt file on the phone and tap «load code from file».", "Zaloguj się, aby głosować, zapisywać, komentować i publikować. Na komputerze wygeneruj kod w tools/pc-login, zapisz go jako plik .txt w telefonie i naciśnij «wczytaj kod z pliku»."),
    ("profile_your_posts", "i tuoi post", "your posts", "twoje posty"),
    ("profile_saved", "salvati", "saved", "zapisane"),
    ("navigation_failed", "Impossibile aprire la pagina.", "The page could not be opened.", "Nie udało się otworzyć strony."),
    ("login_footnote", "L'accesso usa gli stessi server di autenticazione dell'app Android ufficiale (www.reddit.com/api/v1/access_token).", "Sign-in uses the same authentication servers as the official Android app (www.reddit.com/api/v1/access_token).", "Logowanie korzysta z tych samych serwerów uwierzytelniania co oficjalna aplikacja na Androida (www.reddit.com/api/v1/access_token)."),
    ("logging_in", "Accesso in corso…", "Signing in…", "Logowanie…"),
    ("login_ok", "Accesso effettuato.", "Signed in.", "Zalogowano."),
    ("login_missing", "Inserisci username e password.", "Enter username and password.", "Wprowadź nazwę użytkownika i hasło."),
    ("login_bad_credentials", "Credenziali non valide.", "Wrong username or password.", "Błędna nazwa użytkownika lub hasło."),
    ("login_2fa", "L'account usa la verifica in due passaggi: non ancora supportata.", "This account uses two-factor authentication: not supported yet.", "To konto używa weryfikacji dwustopniowej: jeszcze nieobsługiwana."),
    ("login_network", "Errore di rete. Controlla la connessione e riprova.", "Network error. Check your connection and try again.", "Błąd sieci. Sprawdź połączenie i spróbuj ponownie."),
    ("login_failed", "Accesso non riuscito ({0}).", "Sign-in failed ({0}).", "Logowanie nieudane ({0})."),
    ("login_success", "Accesso effettuato come u/{0}.", "Signed in as u/{0}.", "Zalogowano jako u/{0}."),
    ("login_web_btn", "oppure accedi dal browser", "or sign in via browser", "albo zaloguj przez przeglądarkę"),
    ("login_script_needed", "Per l'accesso con password reddit richiede un'app OAuth di tipo \"script\": creala su reddit.com/prefs/apps (30 secondi) e incolla client id e secret nelle impostazioni.", "Password sign-in requires a \"script\" type OAuth app: create one at reddit.com/prefs/apps (30 seconds) and paste its client id and secret in settings.", "Logowanie hasłem wymaga aplikacji OAuth typu \"script\": utwórz ją na reddit.com/prefs/apps (30 sekund) i wklej client id oraz secret w ustawieniach."),
    ("post_web_note", "Commenti non disponibili in navigazione anonima: accedi per leggere e scrivere commenti.", "Comments are not available while browsing anonymously: sign in to read and write comments.", "Komentarze są niedostępne podczas anonimowego przeglądania: zaloguj się, aby czytać i pisać komentarze."),
    ("post_nsfw_login", "Questo post è segnato come contenuto per adulti: accedi per vederlo.", "This post is marked as adult content: sign in to view it.", "Ten post jest oznaczony jako treść dla dorosłych: zaloguj się, aby go zobaczyć."),
    ("client_secret_label", "secret dell'app (script)", "app secret (script)", "sekret aplikacji (script)"),
    # loading/empty states (progress indicator must spin ONLY for busy states)
    ("feed_loading", "Caricamento della front page…", "Loading the front page…", "Ładowanie strony głównej…"),
    ("popular_loading", "Caricamento dei post popolari…", "Loading popular posts…", "Ładowanie popularnych postów…"),
    ("no_posts", "Nessun post disponibile.", "No posts available.", "Brak dostępnych postów."),
    ("feed_unavailable", "Feed temporaneamente non disponibile. Controlla la connessione e riprova.", "Feed temporarily unavailable. Check your connection and try again.", "Kanał jest tymczasowo niedostępny. Sprawdź połączenie i spróbuj ponownie."),
    ("post_loading", "Caricamento del post…", "Loading the post…", "Ładowanie posta…"),
    ("post_load_failed", "Impossibile caricare il post. Controlla la connessione.", "Could not load the post. Check the connection.", "Nie można załadować posta. Sprawdź połączenie."),
    ("community_missing", "Community non specificata.", "No community specified.", "Nie podano społeczności."),
    ("community_loading", "Caricamento di r/{0}…", "Loading r/{0}…", "Ładowanie r/{0}…"),
    ("community_no_posts", "Nessun post in questa community.", "No posts in this community.", "Brak postów w tej społeczności."),
    ("user_missing", "Utente non specificato.", "No user specified.", "Nie podano użytkownika."),
    ("profile_loading", "Caricamento del profilo…", "Loading the profile…", "Ładowanie profilu…"),
    ("profile_no_content", "Nessun contenuto pubblico visibile.", "No public content visible.", "Brak widocznych publicznych treści."),
    ("log_exported", "Log esportato in Pictures\\SavedPictures come:\n{0}", "Log exported to Pictures\\SavedPictures as:\n{0}", "Log wyeksportowany do Pictures\\SavedPictures jako:\n{0}"),
    ("export_failed", "Export non riuscito: {0}", "Export failed: {0}", "Eksport nieudany: {0}"),
    ("font_preview", "anteprima: il testo dei post segue questa scala ({0}×)", "preview: post text follows this scale ({0}×)", "podgląd: tekst postów w tej skali ({0}×)"),
    ("cache_cleared", "Cache svuotata ({0} KB rimanenti).", "Cache cleared ({0} KB left).", "Pamięć podręczna wyczyszczona ({0} KB pozostało)."),
    ("select_log", "Seleziona un file di log da esportare.", "Select a log file to export.", "Wybierz plik logu do wyeksportowania."),
]

# aliases: literal (as it appears in code) -> key
ALIAS = {
    "str_select_log": "select_log",
}

# do not translate these UI literals (design words kept identical)
SKIP = {"Windit", "r/", "u/", "r/…", "u/…", "best", "hot", "new", "rising", "Cache", "Log"}

lit2key = {}
for slug, it, en, pl in T:
    key = "str_" + slug
    if it in SKIP:
        continue
    lit2key[it] = key

# ---------------------------------------------------------------- dictionaries
def xml_escape(s):
    # Escape only bare '&' so pre-escaped entities (e.g. &quot;) are not double-escaped
    s = re.sub(r'&(?!amp;|lt;|gt;|quot;|apos;|#\d+;|#x[0-9a-fA-F]+;)', '&amp;', s)
    return s.replace("<", "&lt;").replace(">", "&gt;")

def write_dict(lang_idx, path):
    lines = [
        '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
        '                    xmlns:sys="clr-namespace:System;assembly=mscorlib">',
        f'    <!-- Windit UI strings ({["it","en","pl"][lang_idx]}). Generated by tools/build_i18n.py. -->',
    ]
    for slug, it, en, pl in T:
        val = (it, en, pl)[lang_idx]
        lines.append(f'    <sys:String x:Key="str_{slug}">{xml_escape(val)}</sys:String>')
    lines.append("</ResourceDictionary>")
    open(path, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")

write_dict(0, os.path.join(ROOT, "Themes", "Strings_it.xaml"))
write_dict(1, os.path.join(ROOT, "Themes", "Strings_en.xaml"))
write_dict(2, os.path.join(ROOT, "Themes", "Strings_pl.xaml"))
print("dictionaries written (it/en/pl)")

# --------------------------------------------------------------- XAML rewrite
xaml_count = 0
for dp, _, fs in os.walk(ROOT):
    if "Bin" in dp or "obj" in dp or "Themes" in dp:
        continue
    for f in fs:
        if not f.endswith(".xaml"):
            continue
        p = os.path.join(dp, f)
        t = open(p, encoding="utf-8-sig").read()
        orig = t
        def repl(m):
            global xaml_count
            attr, val = m.group(1), m.group(2)
            if val in lit2key:
                xaml_count += 1
                return f'{attr}="{{StaticResource {lit2key[val]}}}"'
            return m.group(0)
        t = re.sub(r'(Text|Content|Header)="([^"{][^"]*)"', repl, t)
        if t != orig:
            open(p, "w", encoding="utf-8", newline="\n").write(t)
print("xaml literals replaced:", xaml_count)

# ------------------------------------------------------------------ C# rewrite
cs_count = 0
for dp, _, fs in os.walk(ROOT):
    if "Bin" in dp or "obj" in dp:
        continue
    for f in fs:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dp, f)
        t = open(p, encoding="utf-8-sig").read()
        orig = t
        def repl_lit(m):
            global cs_count
            val = m.group(2)
            if val in lit2key:
                cs_count += 1
                return m.group(1) + 'Windit.Util.L10n.T("' + lit2key[val] + '")' + m.group(3)
            return m.group(0)
        # MessageBox.Show("...",   SetStatus(x, "..."),   .Text = "..."
        t = re.sub(r'(MessageBox\.Show\()"([^"]*)"(,\s|\))', repl_lit, t)
        t = re.sub(r'(SetStatus\([A-Za-z]+, )"([^"]*)"(\))', repl_lit, t)
        t = re.sub(r'(\.Text = )"([^"]*)"()', repl_lit, t)
        # MessageBox caption "Registri"
        t = t.replace(', "Registri", MessageBoxButton.OK)', ', Windit.Util.L10n.T("str_logs_title"), MessageBoxButton.OK)')
        if t != orig:
            open(p, "w", encoding="utf-8", newline="\n").write(t)
print("c# literals replaced:", cs_count)

json.dump({k: v for v, k in ((lit2key[l], l) for l in lit2key)},
          open(r"C:\Users\Vincenzo\AppData\Local\Temp\i18n_keys.json", "w", encoding="utf-8"),
          ensure_ascii=False, indent=1)
print("keys:", len(lit2key))