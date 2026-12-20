namespace NowPlayingHud;

public static partial class Strings
{
    /// <summary>
    /// Texts from <see cref="T.PreferredApp"/> on, in enum order: PreferredApp (submenu), PreferredAppAuto, PreferredAppHint (below the list of apps), ShowPlayState,
    /// Appearance (submenu), ThirdLineAlbum, ThirdLineProgress (the choices under ThirdLine).
    /// Languages missing here use <see cref="MoreAlias"/>, then English.
    /// </summary>
    private static readonly Dictionary<string, string[]> More6 = new()
    {
        ["en_us"] = new[] { "Preferred app", "Automatic (the app that is playing)", "Apps appear here once they play something", "Show play / pause state", "Appearance", "Album name", "Playback position (progress bar)" },
        ["ja_jp"] = new[] { "優先するアプリ", "自動（再生中のアプリ）", "アプリで何か再生すると、ここに表示されます", "再生 / 停止 状態を表示", "HUD の見た目", "アルバム名", "再生時間" },
        ["de_de"] = new[] { "Bevorzugte App", "Automatisch (die App, die gerade abspielt)", "Apps erscheinen hier, sobald sie etwas abspielen", "Wiedergabe-/Pausenstatus anzeigen", "Aussehen", "Albumname", "Wiedergabeposition (Fortschrittsbalken)" },
        ["fr_fr"] = new[] { "Application prioritaire", "Automatique (l’application en cours de lecture)", "Les applications apparaissent ici dès qu’elles lisent quelque chose", "Afficher l’état lecture / pause", "Apparence", "Nom de l’album", "Position de lecture (barre de progression)" },
        ["es_es"] = new[] { "Aplicación preferida", "Automático (la que está reproduciendo)", "Las aplicaciones aparecen aquí cuando reproducen algo", "Mostrar estado de reproducción / pausa", "Apariencia", "Nombre del álbum", "Posición de reproducción (barra de progreso)" },
        ["es_la"] = new[] { "Aplicación preferida", "Automático (la que está reproduciendo)", "Las aplicaciones aparecen aquí cuando reproducen algo", "Mostrar estado de reproducción / pausa", "Apariencia", "Nombre del álbum", "Posición de reproducción (barra de progreso)" },
        ["it_it"] = new[] { "App preferita", "Automatico (l’app in riproduzione)", "Le app compaiono qui quando riproducono qualcosa", "Mostra stato riproduzione / pausa", "Aspetto", "Nome dell’album", "Posizione di riproduzione (barra di avanzamento)" },
        ["pt_br"] = new[] { "Aplicativo preferido", "Automático (o que está reproduzindo)", "Os aplicativos aparecem aqui quando reproduzem algo", "Mostrar estado de reprodução / pausa", "Aparência", "Nome do álbum", "Posição da reprodução (barra de progresso)" },
        ["pt_pt"] = new[] { "Aplicação preferida", "Automático (a que está a reproduzir)", "As aplicações aparecem aqui quando reproduzem algo", "Mostrar estado de reprodução / pausa", "Aspeto", "Nome do álbum", "Posição da reprodução (barra de progresso)" },
        ["ru_ru"] = new[] { "Приоритетное приложение", "Автоматически (то, что воспроизводит)", "Приложения появятся здесь, когда начнут воспроизведение", "Показывать состояние (воспроизведение / пауза)", "Внешний вид", "Название альбома", "Позиция воспроизведения (полоса прогресса)" },
        ["uk_uk"] = new[] { "Пріоритетна програма", "Автоматично (та, що відтворює)", "Програми з’являться тут, коли почнуть відтворення", "Показувати стан (відтворення / пауза)", "Вигляд", "Назва альбому", "Позиція відтворення (смуга прогресу)" },
        ["bg_bg"] = new[] { "Предпочитано приложение", "Автоматично (това, което възпроизвежда)", "Приложенията се появяват тук, когато възпроизвеждат нещо", "Показване на състоянието (възпроизвеждане / пауза)", "Външен вид", "Име на албума", "Позиция на възпроизвеждане (лента за напредък)" },
        ["ca_es"] = new[] { "Aplicació preferida", "Automàtic (la que està reproduint)", "Les aplicacions apareixen aquí quan reprodueixen alguna cosa", "Mostra l’estat de reproducció / pausa", "Aparença", "Nom de l’àlbum", "Posició de reproducció (barra de progrés)" },
        ["cs_cz"] = new[] { "Upřednostňovaná aplikace", "Automaticky (aplikace, která přehrává)", "Aplikace se zde objeví, jakmile něco přehrají", "Zobrazit stav přehrávání / pauzy", "Vzhled", "Název alba", "Pozice přehrávání (ukazatel průběhu)" },
        ["sk_sk"] = new[] { "Uprednostňovaná aplikácia", "Automaticky (aplikácia, ktorá prehráva)", "Aplikácie sa tu zobrazia, keď niečo prehrajú", "Zobraziť stav prehrávania / pauzy", "Vzhľad", "Názov albumu", "Pozícia prehrávania (ukazovateľ priebehu)" },
        ["da_dk"] = new[] { "Foretrukken app", "Automatisk (appen, der afspiller)", "Apps vises her, når de afspiller noget", "Vis afspilnings-/pausestatus", "Udseende", "Albumnavn", "Afspilningsposition (statuslinje)" },
        ["no_no"] = new[] { "Foretrukket app", "Automatisk (appen som spiller av)", "Apper vises her når de spiller av noe", "Vis avspillings-/pausestatus", "Utseende", "Albumnavn", "Avspillingsposisjon (fremdriftslinje)" },
        ["sv_se"] = new[] { "Prioriterad app", "Automatiskt (appen som spelar)", "Appar visas här när de spelar upp något", "Visa uppspelnings-/pausstatus", "Utseende", "Albumnamn", "Uppspelningsposition (förloppsindikator)" },
        ["fi_fi"] = new[] { "Ensisijainen sovellus", "Automaattinen (toistava sovellus)", "Sovellukset näkyvät täällä, kun ne toistavat jotain", "Näytä toiston tila (toisto / tauko)", "Ulkoasu", "Albumin nimi", "Toistokohta (edistymispalkki)" },
        ["et_ee"] = new[] { "Eelistatud rakendus", "Automaatne (rakendus, mis esitab)", "Rakendused ilmuvad siia, kui need midagi esitavad", "Näita esituse / pausi olekut", "Välimus", "Albumi nimi", "Esituse asukoht (edenemisriba)" },
        ["lv_lv"] = new[] { "Vēlamā lietotne", "Automātiski (lietotne, kas atskaņo)", "Lietotnes parādās šeit, kad tās kaut ko atskaņo", "Rādīt atskaņošanas / pauzes stāvokli", "Izskats", "Albuma nosaukums", "Atskaņošanas pozīcija (norises josla)" },
        ["lt_lt"] = new[] { "Pageidaujama programa", "Automatiškai (programa, kuri groja)", "Programos atsiranda čia, kai ką nors groja", "Rodyti grojimo / pauzės būseną", "Išvaizda", "Albumo pavadinimas", "Grojimo pozicija (eigos juosta)" },
        ["pl_pl"] = new[] { "Preferowana aplikacja", "Automatycznie (aplikacja, która odtwarza)", "Aplikacje pojawią się tutaj, gdy zaczną coś odtwarzać", "Pokazuj stan odtwarzania / pauzy", "Wygląd", "Nazwa albumu", "Pozycja odtwarzania (pasek postępu)" },
        ["hr_hr"] = new[] { "Preferirana aplikacija", "Automatski (aplikacija koja reproducira)", "Aplikacije se pojavljuju ovdje kada nešto reproduciraju", "Prikaži stanje reprodukcije / pauze", "Izgled", "Naziv albuma", "Položaj reprodukcije (traka napretka)" },
        ["sr_sp"] = new[] { "Prioritetna aplikacija", "Automatski (aplikacija koja reprodukuje)", "Aplikacije se pojavljuju ovde kada nešto reprodukuju", "Prikaži stanje reprodukcije / pauze", "Izgled", "Naziv albuma", "Pozicija reprodukcije (traka napretka)" },
        ["sr_sr"] = new[] { "Приоритетна апликација", "Аутоматски (апликација која репродукује)", "Апликације се појављују овде када нешто репродукују", "Прикажи стање репродукције / паузе", "Изглед", "Назив албума", "Позиција репродукције (трака напретка)" },
        ["sl_sl"] = new[] { "Prednostna aplikacija", "Samodejno (aplikacija, ki predvaja)", "Aplikacije se pojavijo tukaj, ko kaj predvajajo", "Prikaži stanje predvajanja / premora", "Videz", "Ime albuma", "Položaj predvajanja (vrstica napredka)" },
        ["mk_mk"] = new[] { "Претпочитана апликација", "Автоматски (апликацијата што репродуцира)", "Апликациите се појавуваат тука кога репродуцираат нешто", "Прикажи состојба на репродукција / пауза", "Изглед", "Име на албумот", "Позиција на репродукција (лента за напредок)" },
        ["el_gr"] = new[] { "Προτιμώμενη εφαρμογή", "Αυτόματα (η εφαρμογή που αναπαράγει)", "Οι εφαρμογές εμφανίζονται εδώ μόλις αναπαράγουν κάτι", "Εμφάνιση κατάστασης αναπαραγωγής / παύσης", "Εμφάνιση", "Όνομα άλμπουμ", "Θέση αναπαραγωγής (γραμμή προόδου)" },
        ["hu_hu"] = new[] { "Előnyben részesített alkalmazás", "Automatikus (az éppen lejátszó alkalmazás)", "Az alkalmazások itt jelennek meg, amint lejátszanak valamit", "Lejátszás / szünet állapotának megjelenítése", "Megjelenés", "Album neve", "Lejátszási pozíció (folyamatjelző)" },
        ["ro_ro"] = new[] { "Aplicație preferată", "Automat (aplicația care redă)", "Aplicațiile apar aici când redau ceva", "Afișează starea redare / pauză", "Aspect", "Numele albumului", "Poziția redării (bară de progres)" },
        ["nl_nl"] = new[] { "Voorkeursapp", "Automatisch (de app die afspeelt)", "Apps verschijnen hier zodra ze iets afspelen", "Afspeel-/pauzestatus tonen", "Weergave", "Albumnaam", "Afspeelpositie (voortgangsbalk)" },
        ["tr_tr"] = new[] { "Öncelikli uygulama", "Otomatik (çalan uygulama)", "Uygulamalar bir şey çaldığında burada görünür", "Oynatma / duraklatma durumunu göster", "Görünüm", "Albüm adı", "Oynatma konumu (ilerleme çubuğu)" },
        ["ka_ge"] = new[] { "უპირატესი აპი", "ავტომატური (აპი, რომელიც უკრავს)", "აპები აქ გამოჩნდება, როცა რამეს დაუკრავენ", "დაკვრის / პაუზის მდგომარეობის ჩვენება", "გარეგნობა", "ალბომის სახელი", "დაკვრის პოზიცია (პროგრესის ზოლი)" },
        ["eu_es"] = new[] { "Lehentasunezko aplikazioa", "Automatikoa (erreproduzitzen ari dena)", "Aplikazioak hemen agertzen dira zerbait erreproduzitzean", "Erakutsi erreprodukzio / pausa egoera", "Itxura", "Albumaren izena", "Erreprodukzio-posizioa (aurrerapen-barra)" },
        ["gl_es"] = new[] { "Aplicación preferida", "Automático (a que está a reproducir)", "As aplicacións aparecen aquí cando reproducen algo", "Mostrar estado de reprodución / pausa", "Aparencia", "Nome do álbum", "Posición de reprodución (barra de progreso)" },
        ["ko_kr"] = new[] { "우선 표시할 앱", "자동 (재생 중인 앱)", "앱에서 무언가를 재생하면 여기에 표시됩니다", "재생 / 일시정지 상태 표시", "모양", "앨범 이름", "재생 위치 (진행 막대)" },
        ["zh_cn"] = new[] { "优先应用", "自动（正在播放的应用）", "应用播放内容后会显示在这里", "显示播放 / 暂停状态", "外观", "专辑名称", "播放进度（进度条）" },
        ["zh_tw"] = new[] { "優先應用程式", "自動（正在播放的應用程式）", "應用程式播放內容後會顯示在這裡", "顯示播放 / 暫停狀態", "外觀", "專輯名稱", "播放進度（進度列）" },
        ["vi_vn"] = new[] { "Ứng dụng ưu tiên", "Tự động (ứng dụng đang phát)", "Ứng dụng sẽ hiện ở đây khi phát nội dung nào đó", "Hiển thị trạng thái phát / tạm dừng", "Giao diện", "Tên album", "Vị trí phát (thanh tiến trình)" },
    };
}
