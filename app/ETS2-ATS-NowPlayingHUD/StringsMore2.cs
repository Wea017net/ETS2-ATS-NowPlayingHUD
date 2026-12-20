namespace NowPlayingHud;

public static partial class Strings
{
    /// <summary>
    /// Texts from <see cref="T.OpacityAuto"/> on, in enum order: OpacityAuto, OpacityCustom, ThirdLine, About, Version, Author
    /// ("custom" agrees with the word for opacity where that matters).
    /// Languages missing here use <see cref="MoreAlias"/>, then English.
    /// </summary>
    private static readonly Dictionary<string, string[]> More2 = new()
    {
        ["en_us"] = new[] { "Automatic (game setting)", "Custom...", "Third line", "About this app...", "Version", "Author" },
        ["ja_jp"] = new[] { "自動（ゲーム設定）", "カスタム...", "3 行目の表示", "このアプリについて...", "バージョン", "制作者" },
        ["de_de"] = new[] { "Automatisch (Spieleinstellung)", "Benutzerdefiniert...", "Dritte Zeile", "Über diese App...", "Version", "Autor" },
        ["fr_fr"] = new[] { "Automatique (paramètre du jeu)", "Personnalisée...", "Troisième ligne", "À propos de cette application...", "Version", "Auteur" },
        ["es_es"] = new[] { "Automática (ajuste del juego)", "Personalizada...", "Tercera línea", "Acerca de esta aplicación...", "Versión", "Autor" },
        ["es_la"] = new[] { "Automática (configuración del juego)", "Personalizada...", "Tercera línea", "Acerca de esta aplicación...", "Versión", "Autor" },
        ["it_it"] = new[] { "Automatica (impostazione del gioco)", "Personalizzata...", "Terza riga", "Informazioni su questa app...", "Versione", "Autore" },
        ["pt_br"] = new[] { "Automática (configuração do jogo)", "Personalizada...", "Terceira linha", "Sobre este aplicativo...", "Versão", "Autor" },
        ["pt_pt"] = new[] { "Automática (definição do jogo)", "Personalizada...", "Terceira linha", "Acerca desta aplicação...", "Versão", "Autor" },
        ["ru_ru"] = new[] { "Автоматически (настройка игры)", "Вручную...", "Третья строка", "О программе...", "Версия", "Автор" },
        ["uk_uk"] = new[] { "Автоматично (налаштування гри)", "Вручну...", "Третій рядок", "Про програму...", "Версія", "Автор" },
        ["bg_bg"] = new[] { "Автоматично (настройка на играта)", "По избор...", "Трети ред", "За приложението...", "Версия", "Автор" },
        ["ca_es"] = new[] { "Automàtica (configuració del joc)", "Personalitzada...", "Tercera línia", "Quant a aquesta aplicació...", "Versió", "Autor" },
        ["cs_cz"] = new[] { "Automaticky (nastavení hry)", "Vlastní...", "Třetí řádek", "O aplikaci...", "Verze", "Autor" },
        ["sk_sk"] = new[] { "Automaticky (nastavenie hry)", "Vlastná...", "Tretí riadok", "O aplikácii...", "Verzia", "Autor" },
        ["da_dk"] = new[] { "Automatisk (spilindstilling)", "Brugerdefineret...", "Tredje linje", "Om denne app...", "Version", "Udvikler" },
        ["no_no"] = new[] { "Automatisk (spillinnstilling)", "Egendefinert...", "Tredje linje", "Om denne appen...", "Versjon", "Utvikler" },
        ["sv_se"] = new[] { "Automatisk (spelinställning)", "Anpassad...", "Tredje raden", "Om appen...", "Version", "Utvecklare" },
        ["fi_fi"] = new[] { "Automaattinen (pelin asetus)", "Mukautettu...", "Kolmas rivi", "Tietoja sovelluksesta...", "Versio", "Tekijä" },
        ["et_ee"] = new[] { "Automaatne (mängu seade)", "Kohandatud...", "Kolmas rida", "Rakenduse teave...", "Versioon", "Autor" },
        ["lv_lv"] = new[] { "Automātiski (spēles iestatījums)", "Pielāgota...", "Trešā rinda", "Par lietotni...", "Versija", "Autors" },
        ["lt_lt"] = new[] { "Automatiškai (žaidimo nustatymas)", "Pasirinktinis...", "Trečia eilutė", "Apie programą...", "Versija", "Autorius" },
        ["pl_pl"] = new[] { "Automatyczna (ustawienie gry)", "Własna...", "Trzeci wiersz", "O aplikacji...", "Wersja", "Autor" },
        ["hr_hr"] = new[] { "Automatski (postavka igre)", "Prilagođeno...", "Treći redak", "O aplikaciji...", "Verzija", "Autor" },
        ["sr_sp"] = new[] { "Automatski (podešavanje igre)", "Prilagođeno...", "Treći red", "O aplikaciji...", "Verzija", "Autor" },
        ["sr_sr"] = new[] { "Аутоматски (подешавање игре)", "Прилагођено...", "Трећи ред", "О апликацији...", "Верзија", "Аутор" },
        ["sl_sl"] = new[] { "Samodejno (nastavitev igre)", "Po meri...", "Tretja vrstica", "O aplikaciji...", "Različica", "Avtor" },
        ["mk_mk"] = new[] { "Автоматски (поставка на играта)", "Личен избор...", "Трет ред", "За апликацијата...", "Верзија", "Автор" },
        ["el_gr"] = new[] { "Αυτόματα (ρύθμιση παιχνιδιού)", "Προσαρμογή...", "Τρίτη γραμμή", "Σχετικά με την εφαρμογή...", "Έκδοση", "Δημιουργός" },
        ["hu_hu"] = new[] { "Automatikus (játékbeállítás)", "Egyéni...", "Harmadik sor", "Az alkalmazásról...", "Verzió", "Készítő" },
        ["ro_ro"] = new[] { "Automat (setarea jocului)", "Personalizat...", "A treia linie", "Despre aplicație...", "Versiune", "Autor" },
        ["nl_nl"] = new[] { "Automatisch (spelinstelling)", "Aangepast...", "Derde regel", "Over deze app...", "Versie", "Maker" },
        ["tr_tr"] = new[] { "Otomatik (oyun ayarı)", "Özel...", "Üçüncü satır", "Bu uygulama hakkında...", "Sürüm", "Geliştirici" },
        ["ka_ge"] = new[] { "ავტომატური (თამაშის პარამეტრი)", "მორგებული...", "მესამე სტრიქონი", "აპის შესახებ...", "ვერსია", "ავტორი" },
        ["eu_es"] = new[] { "Automatikoa (jokoaren ezarpena)", "Pertsonala...", "Hirugarren lerroa", "Aplikazioari buruz...", "Bertsioa", "Egilea" },
        ["gl_es"] = new[] { "Automática (axuste do xogo)", "Personalizada...", "Terceira liña", "Acerca desta aplicación...", "Versión", "Autor" },
        ["ko_kr"] = new[] { "자동 (게임 설정)", "사용자 지정...", "세 번째 줄", "이 앱 정보...", "버전", "제작자" },
        ["zh_cn"] = new[] { "自动（游戏设置）", "自定义...", "第三行", "关于此应用...", "版本", "作者" },
        ["zh_tw"] = new[] { "自動（遊戲設定）", "自訂...", "第三行", "關於此應用程式...", "版本", "作者" },
        ["vi_vn"] = new[] { "Tự động (cài đặt của game)", "Tùy chỉnh...", "Dòng thứ ba", "Giới thiệu ứng dụng...", "Phiên bản", "Tác giả" },
    };
}
