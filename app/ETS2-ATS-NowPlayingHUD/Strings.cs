using System.Globalization;
using System.Text.RegularExpressions;

namespace NowPlayingHud;

/// <summary>Texts of the tray menu (index into each language's array, keep the order).</summary>
public enum T
{
    AlreadyRunning, NoTrack, Connected, NotConnected,
    Opacity, OpacityGame, OpacityFixed, OpacityNotFound,
    ShowWhenPaused, Font, FontDefault, FontCustom, FontUnusable,
    Language, LanguageAuto, AutoStart, Quit, NothingPlaying,
    // StringsMore.cs
    ShowWidget, Hotkey, HotkeyNone, HotkeyPrompt, HotkeyInUse, Clear, Cancel,
    TextPosition, MoveUp, MoveDown, Reset,
    // StringsMore2.cs
    OpacityAuto, OpacityCustom, ThirdLine, About, Version, Author,
    // StringsMore3.cs
    StateNotFound, StateNotInstalled, StateInstalled, StateOutdated, Install, Reinstall, Uninstall,
    CloseGameFirst, InstallDone, UninstallConfirm, UninstallDone, ActionFailed,
    // StringsMore4.cs
    ChooseFolder, AutoDetectFolder, ChooseFolderPrompt, FolderInvalid, ModResolution, PluginNeedsAdmin,
    // StringsMore5.cs
    NonSquareCover, CoverFit, CoverCrop, CoverStretch, CoverCompact,
    // StringsMore6.cs
    PreferredApp, PreferredAppAuto, PreferredAppHint, ShowPlayState, Appearance, ThirdLineAlbum, ThirdLineProgress, SendUsageData, OpenGitHub,
}

/// <summary>
/// Tray menu texts in every language ATS / ETS2 ship (the game's locale codes).
/// Words the game itself uses (background opacity, language, quit ...) follow the game's translation.
/// "Automatic" picks the game's language (g_lang in Documents\&lt;game&gt;\config.cfg), else Windows' language.
/// </summary>
public static partial class Strings
{
    /// <summary>Game locale code and the language's own name, in the order of the game's list.</summary>
    public static readonly (string Code, string Name)[] Languages =
    {
        ("bg_bg", "Български"), ("ca_es", "Català"), ("cs_cz", "Čeština"), ("da_dk", "Dansk"),
        ("de_de", "Deutsch"), ("el_gr", "Ελληνικά"), ("en_gb", "English (UK)"), ("en_us", "English (US)"),
        ("es_es", "Español"), ("es_la", "Español (Latinoamérica)"), ("et_ee", "Eesti"), ("eu_es", "Euskara"),
        ("fi_fi", "Suomi"), ("fr_ca", "Français (Canada)"), ("fr_fr", "Français"), ("gl_es", "Galego"),
        ("hr_hr", "Hrvatski"), ("hu_hu", "Magyar"), ("it_it", "Italiano"), ("ja_jp", "日本語"),
        ("ka_ge", "ქართული"), ("ko_kr", "한국어"), ("lt_lt", "Lietuvių"), ("lv_lv", "Latviešu"),
        ("mk_mk", "Македонски"), ("nl_nl", "Nederlands"), ("no_no", "Norsk"), ("pl_pl", "Polski"),
        ("pl_si", "Ślōnski"), ("pt_br", "Português (Brasil)"), ("pt_pt", "Português (Portugal)"), ("ro_ro", "Română"),
        ("ru_ru", "Русский"), ("sk_sk", "Slovenčina"), ("sl_sl", "Slovenščina"), ("sr_sp", "Srpski (latinica)"),
        ("sr_sr", "Српски (ћирилица)"), ("sv_se", "Svenska"), ("tr_tr", "Türkçe"), ("uk_uk", "Українська"),
        ("vi_vn", "Tiếng Việt"), ("zh_cn", "简体中文"), ("zh_tw", "繁體中文"),
    };

    private static readonly string[] En =
    {
        "ETS2/ATS NowPlayingHUD is already running (see the system tray).",
        "♪ Nothing is playing",
        "● Showing in game",
        "○ Not connected to the game (check the HUD mod and plugin)",
        "Background opacity", " (game setting)", " (fixed)", " (game setting not found)",
        "Show while paused", "Font", "Default (game font)", "Custom...",
        "This font can't be used. Please choose another font.",
        "Language", "Automatic (game language)", "Start with Windows", "Quit", "Nothing playing",
    };

    private static readonly string[] Pl =
    {
        "ETS2/ATS NowPlayingHUD jest już uruchomiony (zobacz obszar powiadomień).",
        "♪ Nic nie jest odtwarzane",
        "● Wyświetlane w grze",
        "○ Brak połączenia z grą (sprawdź mod HUD i wtyczkę)",
        "Przezroczystość tła", " (ustawienie gry)", " (stała)", " (nie znaleziono ustawienia gry)",
        "Pokazuj podczas pauzy", "Czcionka", "Domyślna (czcionka gry)", "Własna...",
        "Tej czcionki nie można użyć. Wybierz inną.",
        "Język", "Automatyczny (język gry)", "Uruchamiaj z systemem Windows", "Wyjdź", "Nic nie jest odtwarzane",
    };

    private static readonly Dictionary<string, string[]> Table = new()
    {
        ["en_us"] = En,
        ["en_gb"] = En,
        ["ja_jp"] = new[]
        {
            "ETS2/ATS NowPlayingHUD はすでに起動しています（システムトレイ）。",
            "♪ 再生中の曲はありません",
            "● ゲームに表示中",
            "○ ゲーム未接続（HUD Mod とプラグインを確認）",
            "背景の不透明度", "（ゲーム設定）", "（カスタム）", "（ゲーム設定が見つかりません）",
            "一時停止中も表示", "フォント", "デフォルト（ゲームのフォント）", "カスタム...",
            "このフォントは使えません。別のフォントを選んでください。",
            "言語", "自動（ゲームの言語）", "Windows の起動時に開始", "終了", "再生なし",
        },
        ["de_de"] = new[]
        {
            "ETS2/ATS NowPlayingHUD läuft bereits (siehe Infobereich der Taskleiste).",
            "♪ Es wird nichts abgespielt",
            "● Wird im Spiel angezeigt",
            "○ Keine Verbindung zum Spiel (HUD-Mod und Plugin prüfen)",
            "Hintergrundtransparenz", " (Spieleinstellung)", " (fest)", " (Spieleinstellung nicht gefunden)",
            "Auch bei Pause anzeigen", "Schriftart", "Standard (Spielschrift)", "Benutzerdefiniert...",
            "Diese Schriftart kann nicht verwendet werden. Bitte wähle eine andere.",
            "Sprache", "Automatisch (Spielsprache)", "Mit Windows starten", "Beenden", "Keine Wiedergabe",
        },
        ["fr_fr"] = new[]
        {
            "ETS2/ATS NowPlayingHUD est déjà en cours d’exécution (zone de notification).",
            "♪ Aucune lecture en cours",
            "● Affiché dans le jeu",
            "○ Non connecté au jeu (vérifiez le mod HUD et le plugin)",
            "Opacité de l’arrière-plan", " (paramètre du jeu)", " (fixe)", " (paramètre du jeu introuvable)",
            "Afficher pendant la pause", "Police", "Par défaut (police du jeu)", "Personnalisée...",
            "Cette police ne peut pas être utilisée. Veuillez en choisir une autre.",
            "Langue", "Automatique (langue du jeu)", "Démarrer avec Windows", "Quitter", "Aucune lecture",
        },
        ["es_es"] = new[]
        {
            "ETS2/ATS NowPlayingHUD ya se está ejecutando (área de notificación).",
            "♪ No se está reproduciendo nada",
            "● Mostrándose en el juego",
            "○ Sin conexión con el juego (comprueba el mod HUD y el plugin)",
            "Opacidad del fondo", " (ajuste del juego)", " (fijo)", " (no se encontró el ajuste del juego)",
            "Mostrar en pausa", "Fuente", "Predeterminada (fuente del juego)", "Personalizada...",
            "Esta fuente no se puede usar. Elige otra.",
            "Idioma", "Automático (idioma del juego)", "Iniciar con Windows", "Salir", "Nada en reproducción",
        },
        ["es_la"] = new[]
        {
            "ETS2/ATS NowPlayingHUD ya se está ejecutando (área de notificación).",
            "♪ No se está reproduciendo nada",
            "● Mostrándose en el juego",
            "○ Sin conexión con el juego (revisa el mod HUD y el plugin)",
            "Opacidad del fondo", " (configuración del juego)", " (fija)", " (no se encontró la configuración del juego)",
            "Mostrar en pausa", "Fuente", "Predeterminada (fuente del juego)", "Personalizada...",
            "Esta fuente no se puede usar. Elige otra.",
            "Idioma", "Automático (idioma del juego)", "Iniciar con Windows", "Salir", "Nada en reproducción",
        },
        ["it_it"] = new[]
        {
            "ETS2/ATS NowPlayingHUD è già in esecuzione (area di notifica).",
            "♪ Nessun brano in riproduzione",
            "● Visualizzato nel gioco",
            "○ Non connesso al gioco (controlla la mod HUD e il plugin)",
            "Opacità dello sfondo", " (impostazione del gioco)", " (fissa)", " (impostazione del gioco non trovata)",
            "Mostra in pausa", "Carattere", "Predefinito (carattere del gioco)", "Personalizzato...",
            "Questo carattere non può essere usato. Scegline un altro.",
            "Lingua", "Automatica (lingua del gioco)", "Avvia con Windows", "Esci", "Nessuna riproduzione",
        },
        ["pt_br"] = new[]
        {
            "O ETS2/ATS NowPlayingHUD já está em execução (área de notificação).",
            "♪ Nada tocando",
            "● Exibindo no jogo",
            "○ Sem conexão com o jogo (verifique o mod de HUD e o plugin)",
            "Opacidade do plano de fundo", " (configuração do jogo)", " (fixa)", " (configuração do jogo não encontrada)",
            "Mostrar quando pausado", "Fonte", "Padrão (fonte do jogo)", "Personalizada...",
            "Esta fonte não pode ser usada. Escolha outra.",
            "Idioma", "Automático (idioma do jogo)", "Iniciar com o Windows", "Sair", "Nada tocando",
        },
        ["pt_pt"] = new[]
        {
            "O ETS2/ATS NowPlayingHUD já está em execução (área de notificação).",
            "♪ Nada em reprodução",
            "● A mostrar no jogo",
            "○ Sem ligação ao jogo (verifique o mod de HUD e o plugin)",
            "Opacidade do fundo", " (definição do jogo)", " (fixa)", " (definição do jogo não encontrada)",
            "Mostrar em pausa", "Tipo de letra", "Predefinido (tipo de letra do jogo)", "Personalizado...",
            "Este tipo de letra não pode ser utilizado. Escolha outro.",
            "Idioma", "Automático (idioma do jogo)", "Iniciar com o Windows", "Sair", "Nada em reprodução",
        },
        ["ru_ru"] = new[]
        {
            "ETS2/ATS NowPlayingHUD уже запущен (см. область уведомлений).",
            "♪ Ничего не воспроизводится",
            "● Отображается в игре",
            "○ Нет связи с игрой (проверьте HUD-мод и плагин)",
            "Прозрачность фона", " (настройка игры)", " (фиксированная)", " (настройка игры не найдена)",
            "Показывать на паузе", "Шрифт", "По умолчанию (шрифт игры)", "Другой...",
            "Этот шрифт нельзя использовать. Выберите другой.",
            "Язык", "Автоматически (язык игры)", "Запускать вместе с Windows", "Выход", "Ничего не воспроизводится",
        },
        ["uk_uk"] = new[]
        {
            "ETS2/ATS NowPlayingHUD уже запущено (див. область сповіщень).",
            "♪ Нічого не відтворюється",
            "● Відображається в грі",
            "○ Немає зв’язку з грою (перевірте HUD-мод і плагін)",
            "Прозорість фону", " (налаштування гри)", " (фіксована)", " (налаштування гри не знайдено)",
            "Показувати на паузі", "Шрифт", "За замовчуванням (шрифт гри)", "Інший...",
            "Цей шрифт не можна використати. Виберіть інший.",
            "Мова", "Автоматично (мова гри)", "Запускати разом із Windows", "Вийти", "Нічого не відтворюється",
        },
        ["bg_bg"] = new[]
        {
            "ETS2/ATS NowPlayingHUD вече работи (вижте областта за известия).",
            "♪ Нищо не се възпроизвежда",
            "● Показва се в играта",
            "○ Няма връзка с играта (проверете HUD мода и плъгина)",
            "Непрозрачност на фона", " (настройка на играта)", " (фиксирана)", " (настройката на играта не е намерена)",
            "Показване при пауза", "Шрифт", "По подразбиране (шрифт на играта)", "По избор...",
            "Този шрифт не може да се използва. Изберете друг.",
            "Език", "Автоматично (езикът на играта)", "Стартиране с Windows", "Изход", "Нищо не се възпроизвежда",
        },
        ["ca_es"] = new[]
        {
            "ETS2/ATS NowPlayingHUD ja s’està executant (àrea de notificació).",
            "♪ No s’està reproduint res",
            "● Es mostra al joc",
            "○ Sense connexió amb el joc (comproveu el mod HUD i el connector)",
            "Opacitat del fons", " (configuració del joc)", " (fixa)", " (no s’ha trobat la configuració del joc)",
            "Mostra en pausa", "Tipus de lletra", "Per defecte (tipus de lletra del joc)", "Personalitzat...",
            "Aquest tipus de lletra no es pot utilitzar. Trieu-ne un altre.",
            "Idioma", "Automàtic (idioma del joc)", "Inicia amb Windows", "Sortir", "No es reprodueix res",
        },
        ["cs_cz"] = new[]
        {
            "ETS2/ATS NowPlayingHUD už běží (viz oznamovací oblast).",
            "♪ Nic se nepřehrává",
            "● Zobrazuje se ve hře",
            "○ Nepřipojeno ke hře (zkontrolujte HUD mód a plugin)",
            "Průhlednost pozadí", " (nastavení hry)", " (pevná)", " (nastavení hry nenalezeno)",
            "Zobrazit i při pozastavení", "Písmo", "Výchozí (písmo hry)", "Vlastní...",
            "Toto písmo nelze použít. Vyberte jiné.",
            "Jazyk", "Automaticky (jazyk hry)", "Spouštět s Windows", "Ukončit", "Nic se nepřehrává",
        },
        ["sk_sk"] = new[]
        {
            "ETS2/ATS NowPlayingHUD už je spustený (pozrite oblasť oznámení).",
            "♪ Nič sa neprehráva",
            "● Zobrazuje sa v hre",
            "○ Nepripojené k hre (skontrolujte HUD mód a plugin)",
            "Priehľadnosť pozadia", " (nastavenie hry)", " (pevná)", " (nastavenie hry sa nenašlo)",
            "Zobraziť aj pri pozastavení", "Písmo", "Predvolené (písmo hry)", "Vlastné...",
            "Toto písmo nemožno použiť. Vyberte iné.",
            "Jazyk", "Automaticky (jazyk hry)", "Spúšťať s Windows", "Odísť", "Nič sa neprehráva",
        },
        ["da_dk"] = new[]
        {
            "ETS2/ATS NowPlayingHUD kører allerede (se meddelelsesområdet).",
            "♪ Der afspilles intet",
            "● Vises i spillet",
            "○ Ikke forbundet til spillet (tjek HUD-mod og plugin)",
            "Baggrundstransparens", " (spilindstilling)", " (fast)", " (spilindstilling ikke fundet)",
            "Vis under pause", "Skrifttype", "Standard (spillets skrifttype)", "Brugerdefineret...",
            "Denne skrifttype kan ikke bruges. Vælg en anden.",
            "Sprog", "Automatisk (spillets sprog)", "Start med Windows", "Afslut", "Intet afspilles",
        },
        ["no_no"] = new[]
        {
            "ETS2/ATS NowPlayingHUD kjører allerede (se varslingsområdet).",
            "♪ Ingenting spilles av",
            "● Vises i spillet",
            "○ Ikke koblet til spillet (sjekk HUD-moden og programtillegget)",
            "Bakgrunnens gjennomsiktighet", " (spillinnstilling)", " (fast)", " (fant ikke spillinnstillingen)",
            "Vis under pause", "Skrift", "Standard (spillets skrift)", "Egendefinert...",
            "Denne skriften kan ikke brukes. Velg en annen.",
            "Språk", "Automatisk (spillets språk)", "Start med Windows", "Avslutt", "Ingenting spilles av",
        },
        ["sv_se"] = new[]
        {
            "ETS2/ATS NowPlayingHUD körs redan (se meddelandefältet).",
            "♪ Inget spelas upp",
            "● Visas i spelet",
            "○ Inte ansluten till spelet (kontrollera HUD-modden och pluginet)",
            "Bakgrundens ogenomskinlighet", " (spelinställning)", " (fast)", " (spelinställningen hittades inte)",
            "Visa vid paus", "Teckensnitt", "Standard (spelets teckensnitt)", "Anpassat...",
            "Det här teckensnittet kan inte användas. Välj ett annat.",
            "Språk", "Automatiskt (spelets språk)", "Starta med Windows", "Avsluta", "Inget spelas upp",
        },
        ["fi_fi"] = new[]
        {
            "ETS2/ATS NowPlayingHUD on jo käynnissä (katso ilmoitusalue).",
            "♪ Mitään ei toisteta",
            "● Näytetään pelissä",
            "○ Ei yhteyttä peliin (tarkista HUD-modi ja liitännäinen)",
            "Taustan peittävyys", " (pelin asetus)", " (kiinteä)", " (pelin asetusta ei löytynyt)",
            "Näytä myös tauolla", "Fontti", "Oletus (pelin fontti)", "Mukautettu...",
            "Tätä fonttia ei voi käyttää. Valitse toinen.",
            "Kieli", "Automaattinen (pelin kieli)", "Käynnistä Windowsin mukana", "Lopeta", "Ei toistoa",
        },
        ["et_ee"] = new[]
        {
            "ETS2/ATS NowPlayingHUD juba töötab (vt teavitusala).",
            "♪ Midagi ei mängi",
            "● Kuvatakse mängus",
            "○ Mänguga pole ühendust (kontrolli HUD-modi ja pistikprogrammi)",
            "Tausta läbipaistmatus", " (mängu seade)", " (fikseeritud)", " (mängu seadet ei leitud)",
            "Näita ka pausi ajal", "Font", "Vaikimisi (mängu font)", "Kohandatud...",
            "Seda fonti ei saa kasutada. Vali mõni muu.",
            "Keel", "Automaatne (mängu keel)", "Käivita koos Windowsiga", "Välju", "Midagi ei mängi",
        },
        ["lv_lv"] = new[]
        {
            "ETS2/ATS NowPlayingHUD jau darbojas (skatiet paziņojumu apgabalu).",
            "♪ Nekas netiek atskaņots",
            "● Tiek rādīts spēlē",
            "○ Nav savienojuma ar spēli (pārbaudiet HUD modu un spraudni)",
            "Fona necaurredzamība", " (spēles iestatījums)", " (fiksēts)", " (spēles iestatījums nav atrasts)",
            "Rādīt arī pauzē", "Fonts", "Noklusējuma (spēles fonts)", "Pielāgots...",
            "Šo fontu nevar izmantot. Lūdzu, izvēlieties citu.",
            "Valoda", "Automātiski (spēles valoda)", "Palaist kopā ar Windows", "Iziet", "Nekas netiek atskaņots",
        },
        ["lt_lt"] = new[]
        {
            "ETS2/ATS NowPlayingHUD jau veikia (žr. pranešimų sritį).",
            "♪ Niekas negroja",
            "● Rodoma žaidime",
            "○ Neprisijungta prie žaidimo (patikrinkite HUD modifikaciją ir papildinį)",
            "Fono permatomumas", " (žaidimo nustatymas)", " (fiksuotas)", " (žaidimo nustatymas nerastas)",
            "Rodyti ir pristabdžius", "Šriftas", "Numatytasis (žaidimo šriftas)", "Kitas...",
            "Šio šrifto naudoti negalima. Pasirinkite kitą.",
            "Kalba", "Automatiškai (žaidimo kalba)", "Paleisti kartu su Windows", "Baigti", "Niekas negroja",
        },
        ["pl_pl"] = Pl,
        // Silesian: the game's own Silesian words, Polish for the rest
        ["pl_si"] = Pl.Select((s, i) => i switch
        {
            (int)T.FontCustom => "Włŏsny...",
            (int)T.Language => "Mŏwa",
            (int)T.Quit => "Wychōd",
            _ => s,
        }).ToArray(),
        ["hr_hr"] = new[]
        {
            "ETS2/ATS NowPlayingHUD već je pokrenut (vidi područje obavijesti).",
            "♪ Ništa se ne reproducira",
            "● Prikazuje se u igri",
            "○ Nema veze s igrom (provjeri HUD mod i dodatak)",
            "Neprozirnost pozadine", " (postavka igre)", " (fiksno)", " (postavka igre nije pronađena)",
            "Prikaži i tijekom pauze", "Font", "Zadano (font igre)", "Prilagođeno...",
            "Ovaj font nije moguće koristiti. Odaberi drugi.",
            "Jezik", "Automatski (jezik igre)", "Pokreni s Windowsima", "Izlaz", "Ništa se ne reproducira",
        },
        ["sr_sp"] = new[]
        {
            "ETS2/ATS NowPlayingHUD je već pokrenut (pogledajte sistemsku traku).",
            "♪ Ništa se ne reprodukuje",
            "● Prikazuje se u igri",
            "○ Nema veze sa igrom (proverite HUD mod i dodatak)",
            "Neprozirnost pozadine", " (podešavanje igre)", " (fiksno)", " (podešavanje igre nije pronađeno)",
            "Prikaži i tokom pauze", "Font", "Podrazumevani (font igre)", "Prilagođeni...",
            "Ovaj font ne može da se koristi. Izaberite drugi.",
            "Jezik", "Automatski (jezik igre)", "Pokreni sa Windows-om", "Izađi", "Ništa se ne reprodukuje",
        },
        ["sr_sr"] = new[]
        {
            "ETS2/ATS NowPlayingHUD је већ покренут (погледајте системску траку).",
            "♪ Ништа се не репродукује",
            "● Приказује се у игри",
            "○ Нема везе са игром (проверите HUD мод и додатак)",
            "Непрозирност позадине", " (подешавање игре)", " (фиксно)", " (подешавање игре није пронађено)",
            "Прикажи и током паузе", "Фонт", "Подразумевани (фонт игре)", "Прилагођени...",
            "Овај фонт не може да се користи. Изаберите други.",
            "Језик", "Аутоматски (језик игре)", "Покрени са Windows-ом", "Изађи", "Ништа се не репродукује",
        },
        ["sl_sl"] = new[]
        {
            "ETS2/ATS NowPlayingHUD že teče (glejte območje za obvestila).",
            "♪ Nič se ne predvaja",
            "● Prikazano v igri",
            "○ Ni povezave z igro (preverite HUD mod in vtičnik)",
            "Prosojnost ozadja", " (nastavitev igre)", " (fiksno)", " (nastavitve igre ni mogoče najti)",
            "Prikaži tudi med premorom", "Pisava", "Privzeta (pisava igre)", "Po meri...",
            "Te pisave ni mogoče uporabiti. Izberite drugo.",
            "Jezik", "Samodejno (jezik igre)", "Zaženi z Windows", "Izhod", "Nič se ne predvaja",
        },
        ["mk_mk"] = new[]
        {
            "ETS2/ATS NowPlayingHUD веќе работи (погледнете во областа за известувања).",
            "♪ Ништо не се репродуцира",
            "● Се прикажува во играта",
            "○ Нема врска со играта (проверете го HUD модот и приклучокот)",
            "Непроѕирност на позадината", " (поставка на играта)", " (фиксна)", " (поставката на играта не е пронајдена)",
            "Прикажи и при пауза", "Фонт", "Стандарден (фонт на играта)", "Личен избор...",
            "Овој фонт не може да се користи. Изберете друг.",
            "Јазик", "Автоматски (јазик на играта)", "Стартувај со Windows", "Излез", "Ништо не се репродуцира",
        },
        ["el_gr"] = new[]
        {
            "Το ETS2/ATS NowPlayingHUD εκτελείται ήδη (δείτε την περιοχή ειδοποιήσεων).",
            "♪ Δεν αναπαράγεται τίποτα",
            "● Εμφανίζεται στο παιχνίδι",
            "○ Δεν υπάρχει σύνδεση με το παιχνίδι (ελέγξτε το HUD mod και το πρόσθετο)",
            "Διαφάνεια φόντου", " (ρύθμιση παιχνιδιού)", " (σταθερή)", " (δεν βρέθηκε η ρύθμιση του παιχνιδιού)",
            "Εμφάνιση και σε παύση", "Γραμματοσειρά", "Προεπιλογή (γραμματοσειρά παιχνιδιού)", "Προσαρμογή...",
            "Αυτή η γραμματοσειρά δεν μπορεί να χρησιμοποιηθεί. Επιλέξτε άλλη.",
            "Γλώσσα", "Αυτόματα (γλώσσα παιχνιδιού)", "Εκκίνηση με τα Windows", "Έξοδος", "Δεν αναπαράγεται τίποτα",
        },
        ["hu_hu"] = new[]
        {
            "Az ETS2/ATS NowPlayingHUD már fut (lásd az értesítési területet).",
            "♪ Nincs lejátszás",
            "● Megjelenítve a játékban",
            "○ Nincs kapcsolat a játékkal (ellenőrizd a HUD modot és a plugint)",
            "Háttér átlátszatlansága", " (játékbeállítás)", " (rögzített)", " (a játékbeállítás nem található)",
            "Megjelenítés szüneteltetéskor is", "Betűtípus", "Alapértelmezett (a játék betűtípusa)", "Egyéni...",
            "Ez a betűtípus nem használható. Válassz másikat.",
            "Nyelv", "Automatikus (a játék nyelve)", "Indítás a Windows-zal", "Kilépés", "Nincs lejátszás",
        },
        ["ro_ro"] = new[]
        {
            "ETS2/ATS NowPlayingHUD rulează deja (vezi zona de notificări).",
            "♪ Nu se redă nimic",
            "● Afișat în joc",
            "○ Nu există conexiune cu jocul (verifică modul HUD și pluginul)",
            "Opacitatea fundalului", " (setarea jocului)", " (fixă)", " (setarea jocului nu a fost găsită)",
            "Afișează și în pauză", "Font", "Implicit (fontul jocului)", "Personalizat...",
            "Acest font nu poate fi folosit. Alege altul.",
            "Limbă", "Automat (limba jocului)", "Pornește odată cu Windows", "Ieșire", "Nu se redă nimic",
        },
        ["nl_nl"] = new[]
        {
            "ETS2/ATS NowPlayingHUD is al actief (zie het systeemvak).",
            "♪ Er wordt niets afgespeeld",
            "● Wordt in het spel getoond",
            "○ Geen verbinding met het spel (controleer de HUD-mod en plug-in)",
            "Achtergronddekking", " (spelinstelling)", " (vast)", " (spelinstelling niet gevonden)",
            "Ook tonen bij pauze", "Lettertype", "Standaard (lettertype van het spel)", "Aangepast...",
            "Dit lettertype kan niet worden gebruikt. Kies een ander.",
            "Taal", "Automatisch (taal van het spel)", "Starten met Windows", "Afsluiten", "Niets wordt afgespeeld",
        },
        ["tr_tr"] = new[]
        {
            "ETS2/ATS NowPlayingHUD zaten çalışıyor (bildirim alanına bakın).",
            "♪ Hiçbir şey çalmıyor",
            "● Oyunda gösteriliyor",
            "○ Oyuna bağlı değil (HUD modunu ve eklentiyi kontrol edin)",
            "Arka plan opaklığı", " (oyun ayarı)", " (sabit)", " (oyun ayarı bulunamadı)",
            "Duraklatıldığında da göster", "Yazı tipi", "Varsayılan (oyunun yazı tipi)", "Özel...",
            "Bu yazı tipi kullanılamaz. Lütfen başka bir tane seçin.",
            "Dil", "Otomatik (oyunun dili)", "Windows ile başlat", "Çıkış", "Hiçbir şey çalmıyor",
        },
        ["ka_ge"] = new[]
        {
            "ETS2/ATS NowPlayingHUD უკვე გაშვებულია (იხილეთ შეტყობინებების არე).",
            "♪ არაფერი უკრავს",
            "● ნაჩვენებია თამაშში",
            "○ თამაშთან კავშირი არ არის (შეამოწმეთ HUD მოდი და დანამატი)",
            "ფონის გაუმჭვირვალობა", " (თამაშის პარამეტრი)", " (ფიქსირებული)", " (თამაშის პარამეტრი ვერ მოიძებნა)",
            "ჩვენება პაუზის დროსაც", "შრიფტი", "ნაგულისხმევი (თამაშის შრიფტი)", "მორგებული...",
            "ამ შრიფტის გამოყენება შეუძლებელია. აირჩიეთ სხვა.",
            "ენა", "ავტომატური (თამაშის ენა)", "Windows-თან ერთად გაშვება", "გამოსვლა", "არაფერი უკრავს",
        },
        ["eu_es"] = new[]
        {
            "ETS2/ATS NowPlayingHUD dagoeneko martxan dago (ikusi jakinarazpen-eremua).",
            "♪ Ez da ezer erreproduzitzen ari",
            "● Jokoan erakusten",
            "○ Ez dago jokoarekin konektatuta (egiaztatu HUD moda eta plugina)",
            "Atzeko planoaren opakutasuna", " (jokoaren ezarpena)", " (finkoa)", " (ez da jokoaren ezarpena aurkitu)",
            "Erakutsi pausan ere", "Letra-tipoa", "Lehenetsia (jokoaren letra-tipoa)", "Pertsonala...",
            "Letra-tipo hau ezin da erabili. Aukeratu beste bat.",
            "Hizkuntza", "Automatikoa (jokoaren hizkuntza)", "Abiarazi Windows-ekin", "Atera", "Ez da ezer erreproduzitzen",
        },
        ["gl_es"] = new[]
        {
            "ETS2/ATS NowPlayingHUD xa se está a executar (área de notificación).",
            "♪ Non se está a reproducir nada",
            "● Móstrase no xogo",
            "○ Sen conexión co xogo (comproba o mod HUD e o complemento)",
            "Opacidade do fondo", " (axuste do xogo)", " (fixo)", " (non se atopou o axuste do xogo)",
            "Mostrar en pausa", "Tipo de letra", "Predeterminado (tipo de letra do xogo)", "Personalizado...",
            "Non se pode usar este tipo de letra. Escolle outro.",
            "Idioma", "Automático (idioma do xogo)", "Iniciar con Windows", "Saír", "Non se reproduce nada",
        },
        ["ko_kr"] = new[]
        {
            "ETS2/ATS NowPlayingHUD이 이미 실행 중입니다(알림 영역).",
            "♪ 재생 중인 곡이 없습니다",
            "● 게임에 표시 중",
            "○ 게임에 연결되지 않음(HUD 모드와 플러그인을 확인하세요)",
            "배경 불투명도", " (게임 설정)", " (고정)", " (게임 설정을 찾을 수 없음)",
            "일시 정지 중에도 표시", "글꼴", "기본값 (게임 글꼴)", "사용자 지정...",
            "이 글꼴은 사용할 수 없습니다. 다른 글꼴을 선택하세요.",
            "언어", "자동 (게임 언어)", "Windows 시작 시 실행", "종료", "재생 없음",
        },
        ["zh_cn"] = new[]
        {
            "ETS2/ATS NowPlayingHUD 已在运行（见系统托盘）。",
            "♪ 当前没有播放",
            "● 正在游戏中显示",
            "○ 未连接到游戏（请检查 HUD 模组和插件）",
            "背景不透明度", "（游戏设置）", "（固定）", "（未找到游戏设置）",
            "暂停时也显示", "字体", "默认（游戏字体）", "自定义...",
            "无法使用此字体，请选择其他字体。",
            "语言", "自动（游戏语言）", "开机时启动", "退出", "没有播放",
        },
        ["zh_tw"] = new[]
        {
            "ETS2/ATS NowPlayingHUD 已在執行中（請見系統匣）。",
            "♪ 目前沒有播放",
            "● 正在遊戲中顯示",
            "○ 未連線到遊戲（請檢查 HUD 模組與外掛程式）",
            "背景透明度", "（遊戲設定）", "（固定）", "（找不到遊戲設定）",
            "暫停時也顯示", "字型", "預設（遊戲字型）", "自訂...",
            "無法使用此字型，請選擇其他字型。",
            "語言", "自動（遊戲語言）", "Windows 啟動時執行", "結束", "沒有播放",
        },
        ["vi_vn"] = new[]
        {
            "ETS2/ATS NowPlayingHUD đang chạy (xem khay hệ thống).",
            "♪ Không có gì đang phát",
            "● Đang hiển thị trong game",
            "○ Chưa kết nối với game (kiểm tra mod HUD và plugin)",
            "Độ mờ nền", " (cài đặt của game)", " (cố định)", " (không tìm thấy cài đặt của game)",
            "Hiển thị cả khi tạm dừng", "Phông chữ", "Mặc định (phông chữ của game)", "Tùy chỉnh...",
            "Không thể dùng phông chữ này. Vui lòng chọn phông khác.",
            "Ngôn ngữ", "Tự động (ngôn ngữ của game)", "Khởi động cùng Windows", "Thoát", "Không có gì đang phát",
        },
    };

    static Strings()
    {
        Table["fr_ca"] = Table["fr_fr"];
        // append the texts added later (StringsMore.cs, StringsMore2.cs, StringsMore3.cs, StringsMore4.cs, StringsMore5.cs, StringsMore6.cs); field initializers of all files have run here
        foreach (var code in Table.Keys.ToList())
            foreach (var extra in new[] { More, More2, More3, More4, More5, More6 })
            {
                var more = extra.GetValueOrDefault(code) ?? extra[MoreAlias.GetValueOrDefault(code, "en_us")];
                Table[code] = Table[code].Concat(more).ToArray();
            }
    }

    /// <summary>The language in use (game locale code).</summary>
    public static string Current { get; private set; } = "en_us";

    /// <summary>Use <paramref name="configured"/> (a game locale code) or, if null, the automatic choice.</summary>
    public static void Select(string? configured) =>
        Current = configured != null && Table.ContainsKey(configured) ? configured : Automatic();

    public static string Get(T key) => (Table.GetValueOrDefault(Current) ?? Table["en_us"])[(int)key];

    /// <summary>Every language has a text for every key (self test).</summary>
    public static IEnumerable<string> Check()
    {
        int n = Enum.GetValues<T>().Length;
        foreach (var (code, _) in Languages)
        {
            if (!Table.TryGetValue(code, out var a)) yield return $"{code}: missing";
            else if (a.Length != n) yield return $"{code}: {a.Length} texts, expected {n}";
        }
    }

    // ------------------------------------------------------------ automatic choice
    // g_lang lives in the profile's config.cfg; Documents\<game>\config.cfg only has g_lang_init (first start)
    private static readonly Regex LangRe = new("^uset g_lang \"([a-z]{2}_[a-z]{2})\"", RegexOptions.Multiline);
    private static readonly Regex LangInitRe = new("^uset g_lang_init \"([a-z]{2}_[a-z]{2})\"", RegexOptions.Multiline);

    private static string Automatic() => GameLanguage() ?? WindowsLanguage() ?? "en_us";

    /// <summary>The language set in the game: the active profile (running game first), else the game's first-start language.</summary>
    public static string? GameLanguage()
    {
        if (Match(GameSettings.ActiveProfileConfig(), LangRe) is string profile) return profile;
        var running = Games.Running();
        var globals = (running != null ? new[] { running } : Games.All)
            .Select(g => Path.Combine(Games.DocumentsDir(g), "config.cfg"))
            .Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc);
        foreach (var cfg in globals)
            if (Match(cfg, LangInitRe) is string init) return init;
        return null;
    }

    private static string? Match(string? file, Regex re)
    {
        if (file == null) return null;
        try
        {
            var m = re.Match(File.ReadAllText(file));
            return m.Success && Table.ContainsKey(m.Groups[1].Value) ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    /// <summary>Windows display language mapped to the closest game locale.</summary>
    private static string? WindowsLanguage()
    {
        var c = CultureInfo.CurrentUICulture;
        string two = c.TwoLetterISOLanguageName, name = c.Name.ToLowerInvariant();
        string? code = two switch
        {
            "en" => name == "en-gb" ? "en_gb" : "en_us",
            "es" => name == "es-es" ? "es_es" : "es_la",
            "fr" => name == "fr-ca" ? "fr_ca" : "fr_fr",
            "pt" => name == "pt-br" ? "pt_br" : "pt_pt",
            "zh" => name.Contains("hant") || name is "zh-tw" or "zh-hk" or "zh-mo" ? "zh_tw" : "zh_cn",
            "sr" => name.Contains("cyrl") ? "sr_sr" : "sr_sp",
            "nb" or "nn" or "no" => "no_no",
            "sl" => "sl_sl",
            "uk" => "uk_uk",
            _ => Languages.Select(l => l.Code).FirstOrDefault(l => l.StartsWith(two + "_", StringComparison.Ordinal)),
        };
        return code;
    }
}
