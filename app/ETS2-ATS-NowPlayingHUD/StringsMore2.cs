namespace NowPlayingHud;

public static partial class Strings
{
    /// <summary>
    /// Texts from <see cref="T.OpacityAuto"/> on, in enum order: OpacityAuto, OpacityCustom, ShowAlbum, About, Version, Author
    /// ("custom" agrees with the word for opacity where that matters).
    /// Languages missing here use <see cref="MoreAlias"/>, then English.
    /// </summary>
    private static readonly Dictionary<string, string[]> More2 = new()
    {
        ["en_us"] = new[] { "Automatic (game setting)", "Custom...", "Show album name", "About this app...", "Version", "Author" },
        ["ja_jp"] = new[] { "自動（ゲーム設定）", "カスタム...", "アルバム名を表示", "このアプリについて...", "バージョン", "制作者" },
        ["de_de"] = new[] { "Automatisch (Spieleinstellung)", "Benutzerdefiniert...", "Albumnamen anzeigen", "Über diese App...", "Version", "Autor" },
        ["fr_fr"] = new[] { "Automatique (paramètre du jeu)", "Personnalisée...", "Afficher le nom de l’album", "À propos de cette application...", "Version", "Auteur" },
        ["es_es"] = new[] { "Automática (ajuste del juego)", "Personalizada...", "Mostrar nombre del álbum", "Acerca de esta aplicación...", "Versión", "Autor" },
        ["es_la"] = new[] { "Automática (configuración del juego)", "Personalizada...", "Mostrar nombre del álbum", "Acerca de esta aplicación...", "Versión", "Autor" },
        ["it_it"] = new[] { "Automatica (impostazione del gioco)", "Personalizzata...", "Mostra nome dell’album", "Informazioni su questa app...", "Versione", "Autore" },
        ["pt_br"] = new[] { "Automática (configuração do jogo)", "Personalizada...", "Mostrar nome do álbum", "Sobre este aplicativo...", "Versão", "Autor" },
        ["pt_pt"] = new[] { "Automática (definição do jogo)", "Personalizada...", "Mostrar nome do álbum", "Acerca desta aplicação...", "Versão", "Autor" },
        ["ru_ru"] = new[] { "Автоматически (настройка игры)", "Вручную...", "Показывать название альбома", "О программе...", "Версия", "Автор" },
        ["uk_uk"] = new[] { "Автоматично (налаштування гри)", "Вручну...", "Показувати назву альбому", "Про програму...", "Версія", "Автор" },
        ["bg_bg"] = new[] { "Автоматично (настройка на играта)", "По избор...", "Показване на името на албума", "За приложението...", "Версия", "Автор" },
        ["ca_es"] = new[] { "Automàtica (configuració del joc)", "Personalitzada...", "Mostra el nom de l’àlbum", "Quant a aquesta aplicació...", "Versió", "Autor" },
        ["cs_cz"] = new[] { "Automaticky (nastavení hry)", "Vlastní...", "Zobrazit název alba", "O aplikaci...", "Verze", "Autor" },
        ["sk_sk"] = new[] { "Automaticky (nastavenie hry)", "Vlastná...", "Zobraziť názov albumu", "O aplikácii...", "Verzia", "Autor" },
        ["da_dk"] = new[] { "Automatisk (spilindstilling)", "Brugerdefineret...", "Vis albumnavn", "Om denne app...", "Version", "Udvikler" },
        ["no_no"] = new[] { "Automatisk (spillinnstilling)", "Egendefinert...", "Vis albumnavn", "Om denne appen...", "Versjon", "Utvikler" },
        ["sv_se"] = new[] { "Automatisk (spelinställning)", "Anpassad...", "Visa albumnamn", "Om appen...", "Version", "Utvecklare" },
        ["fi_fi"] = new[] { "Automaattinen (pelin asetus)", "Mukautettu...", "Näytä albumin nimi", "Tietoja sovelluksesta...", "Versio", "Tekijä" },
        ["et_ee"] = new[] { "Automaatne (mängu seade)", "Kohandatud...", "Näita albumi nime", "Rakenduse teave...", "Versioon", "Autor" },
        ["lv_lv"] = new[] { "Automātiski (spēles iestatījums)", "Pielāgota...", "Rādīt albuma nosaukumu", "Par lietotni...", "Versija", "Autors" },
        ["lt_lt"] = new[] { "Automatiškai (žaidimo nustatymas)", "Pasirinktinis...", "Rodyti albumo pavadinimą", "Apie programą...", "Versija", "Autorius" },
        ["pl_pl"] = new[] { "Automatyczna (ustawienie gry)", "Własna...", "Pokazuj nazwę albumu", "O aplikacji...", "Wersja", "Autor" },
        ["hr_hr"] = new[] { "Automatski (postavka igre)", "Prilagođeno...", "Prikaži naziv albuma", "O aplikaciji...", "Verzija", "Autor" },
        ["sr_sp"] = new[] { "Automatski (podešavanje igre)", "Prilagođeno...", "Prikaži naziv albuma", "O aplikaciji...", "Verzija", "Autor" },
        ["sr_sr"] = new[] { "Аутоматски (подешавање игре)", "Прилагођено...", "Прикажи назив албума", "О апликацији...", "Верзија", "Аутор" },
        ["sl_sl"] = new[] { "Samodejno (nastavitev igre)", "Po meri...", "Prikaži ime albuma", "O aplikaciji...", "Različica", "Avtor" },
        ["mk_mk"] = new[] { "Автоматски (поставка на играта)", "Личен избор...", "Прикажи име на албумот", "За апликацијата...", "Верзија", "Автор" },
        ["el_gr"] = new[] { "Αυτόματα (ρύθμιση παιχνιδιού)", "Προσαρμογή...", "Εμφάνιση ονόματος άλμπουμ", "Σχετικά με την εφαρμογή...", "Έκδοση", "Δημιουργός" },
        ["hu_hu"] = new[] { "Automatikus (játékbeállítás)", "Egyéni...", "Albumnév megjelenítése", "Az alkalmazásról...", "Verzió", "Készítő" },
        ["ro_ro"] = new[] { "Automat (setarea jocului)", "Personalizat...", "Afișează numele albumului", "Despre aplicație...", "Versiune", "Autor" },
        ["nl_nl"] = new[] { "Automatisch (spelinstelling)", "Aangepast...", "Albumnaam tonen", "Over deze app...", "Versie", "Maker" },
        ["tr_tr"] = new[] { "Otomatik (oyun ayarı)", "Özel...", "Albüm adını göster", "Bu uygulama hakkında...", "Sürüm", "Geliştirici" },
        ["ka_ge"] = new[] { "ავტომატური (თამაშის პარამეტრი)", "მორგებული...", "ალბომის სახელის ჩვენება", "აპის შესახებ...", "ვერსია", "ავტორი" },
        ["eu_es"] = new[] { "Automatikoa (jokoaren ezarpena)", "Pertsonala...", "Erakutsi albumaren izena", "Aplikazioari buruz...", "Bertsioa", "Egilea" },
        ["gl_es"] = new[] { "Automática (axuste do xogo)", "Personalizada...", "Mostrar nome do álbum", "Acerca desta aplicación...", "Versión", "Autor" },
        ["ko_kr"] = new[] { "자동 (게임 설정)", "사용자 지정...", "앨범 이름 표시", "이 앱 정보...", "버전", "제작자" },
        ["zh_cn"] = new[] { "自动（游戏设置）", "自定义...", "显示专辑名称", "关于此应用...", "版本", "作者" },
        ["zh_tw"] = new[] { "自動（遊戲設定）", "自訂...", "顯示專輯名稱", "關於此應用程式...", "版本", "作者" },
        ["vi_vn"] = new[] { "Tự động (cài đặt của game)", "Tùy chỉnh...", "Hiển thị tên album", "Giới thiệu ứng dụng...", "Phiên bản", "Tác giả" },
    };
}
