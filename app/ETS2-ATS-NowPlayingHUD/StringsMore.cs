namespace NowPlayingHud;

public static partial class Strings
{
    /// <summary>Languages that share another one's texts here.</summary>
    private static readonly Dictionary<string, string> MoreAlias = new()
    {
        ["en_gb"] = "en_us", ["fr_ca"] = "fr_fr", ["pl_si"] = "pl_pl",
    };

    /// <summary>
    /// Texts from <see cref="T.ShowWidget"/> on, in enum order:
    /// ShowWidget, Hotkey, HotkeyNone, HotkeyPrompt, HotkeyInUse, Clear, Cancel, TextPosition, MoveUp, MoveDown, Reset.
    /// </summary>
    private static readonly Dictionary<string, string[]> More = new()
    {
        ["en_us"] = new[]
        {
            "Show widget", "Show/hide hotkey", "None",
            "Press the key combination for showing and hiding the widget (Ctrl / Alt / Shift + a key, or a function key).",
            "This key combination is already used by another app. Please choose another one.",
            "Clear", "Cancel", "Text height position", "Move up", "Move down", "Reset",
        },
        ["ja_jp"] = new[]
        {
            "ウィジェットを表示", "表示切替のホットキー", "なし",
            "ウィジェットの表示・非表示を切り替えるキーを押してください（Ctrl / Alt / Shift とキーの組み合わせ、またはファンクションキー）。",
            "このキーの組み合わせは他のアプリが使っています。別の組み合わせを選んでください。",
            "クリア", "キャンセル", "文字の高さ位置", "上へ", "下へ", "リセット",
        },
        ["de_de"] = new[]
        {
            "Widget anzeigen", "Hotkey zum Ein-/Ausblenden", "Keine",
            "Drücke die Tastenkombination zum Ein- und Ausblenden des Widgets (Strg / Alt / Umschalt + Taste oder eine Funktionstaste).",
            "Diese Tastenkombination wird bereits von einer anderen App verwendet. Bitte wähle eine andere.",
            "Löschen", "Abbrechen", "Vertikale Textposition", "Nach oben", "Nach unten", "Zurücksetzen",
        },
        ["fr_fr"] = new[]
        {
            "Afficher le widget", "Raccourci afficher/masquer", "Aucun",
            "Appuyez sur la combinaison de touches pour afficher ou masquer le widget (Ctrl / Alt / Maj + touche, ou une touche de fonction).",
            "Cette combinaison de touches est déjà utilisée par une autre application. Veuillez en choisir une autre.",
            "Effacer", "Annuler", "Position verticale du texte", "Monter", "Descendre", "Réinitialiser",
        },
        ["es_es"] = new[]
        {
            "Mostrar widget", "Tecla rápida para mostrar/ocultar", "Ninguna",
            "Pulsa la combinación de teclas para mostrar u ocultar el widget (Ctrl / Alt / Mayús + tecla, o una tecla de función).",
            "Otra aplicación ya usa esta combinación de teclas. Elige otra.",
            "Borrar", "Cancelar", "Posición vertical del texto", "Subir", "Bajar", "Restablecer",
        },
        ["es_la"] = new[]
        {
            "Mostrar widget", "Tecla rápida para mostrar/ocultar", "Ninguna",
            "Presiona la combinación de teclas para mostrar u ocultar el widget (Ctrl / Alt / Mayús + tecla, o una tecla de función).",
            "Otra aplicación ya usa esta combinación de teclas. Elige otra.",
            "Borrar", "Cancelar", "Posición vertical del texto", "Subir", "Bajar", "Restablecer",
        },
        ["it_it"] = new[]
        {
            "Mostra widget", "Tasto rapido mostra/nascondi", "Nessuno",
            "Premi la combinazione di tasti per mostrare o nascondere il widget (Ctrl / Alt / Maiusc + tasto, oppure un tasto funzione).",
            "Questa combinazione di tasti è già usata da un’altra app. Scegline un’altra.",
            "Cancella", "Annulla", "Posizione verticale del testo", "Su", "Giù", "Ripristina",
        },
        ["pt_br"] = new[]
        {
            "Mostrar widget", "Atalho para mostrar/ocultar", "Nenhum",
            "Pressione a combinação de teclas para mostrar ou ocultar o widget (Ctrl / Alt / Shift + tecla, ou uma tecla de função).",
            "Esta combinação de teclas já é usada por outro aplicativo. Escolha outra.",
            "Limpar", "Cancelar", "Posição vertical do texto", "Subir", "Descer", "Redefinir",
        },
        ["pt_pt"] = new[]
        {
            "Mostrar widget", "Atalho para mostrar/ocultar", "Nenhum",
            "Prima a combinação de teclas para mostrar ou ocultar o widget (Ctrl / Alt / Shift + tecla, ou uma tecla de função).",
            "Esta combinação de teclas já é utilizada por outra aplicação. Escolha outra.",
            "Limpar", "Cancelar", "Posição vertical do texto", "Subir", "Descer", "Repor",
        },
        ["ru_ru"] = new[]
        {
            "Показывать виджет", "Горячая клавиша показа/скрытия", "Нет",
            "Нажмите сочетание клавиш для показа и скрытия виджета (Ctrl / Alt / Shift + клавиша или функциональная клавиша).",
            "Это сочетание клавиш уже используется другим приложением. Выберите другое.",
            "Очистить", "Отмена", "Положение текста по высоте", "Выше", "Ниже", "Сбросить",
        },
        ["uk_uk"] = new[]
        {
            "Показувати віджет", "Гаряча клавіша показу/приховування", "Немає",
            "Натисніть комбінацію клавіш для показу та приховування віджета (Ctrl / Alt / Shift + клавіша або функціональна клавіша).",
            "Цю комбінацію клавіш уже використовує інша програма. Виберіть іншу.",
            "Очистити", "Скасувати", "Положення тексту по висоті", "Вище", "Нижче", "Скинути",
        },
        ["bg_bg"] = new[]
        {
            "Показване на уиджета", "Клавишна комбинация за показване/скриване", "Няма",
            "Натиснете клавишната комбинация за показване и скриване на уиджета (Ctrl / Alt / Shift + клавиш или функционален клавиш).",
            "Тази клавишна комбинация вече се използва от друго приложение. Изберете друга.",
            "Изчистване", "Отказ", "Вертикална позиция на текста", "Нагоре", "Надолу", "Нулиране",
        },
        ["ca_es"] = new[]
        {
            "Mostra el giny", "Drecera per mostrar/amagar", "Cap",
            "Premeu la combinació de tecles per mostrar o amagar el giny (Ctrl / Alt / Maj + tecla, o una tecla de funció).",
            "Una altra aplicació ja fa servir aquesta combinació de tecles. Trieu-ne una altra.",
            "Esborra", "Cancel·la", "Posició vertical del text", "Amunt", "Avall", "Restableix",
        },
        ["cs_cz"] = new[]
        {
            "Zobrazit widget", "Klávesová zkratka pro zobrazení/skrytí", "Žádná",
            "Stiskněte kombinaci kláves pro zobrazení a skrytí widgetu (Ctrl / Alt / Shift + klávesa nebo funkční klávesa).",
            "Tuto kombinaci kláves už používá jiná aplikace. Vyberte jinou.",
            "Vymazat", "Zrušit", "Svislá poloha textu", "Nahoru", "Dolů", "Obnovit",
        },
        ["sk_sk"] = new[]
        {
            "Zobraziť widget", "Klávesová skratka na zobrazenie/skrytie", "Žiadna",
            "Stlačte kombináciu klávesov na zobrazenie a skrytie widgetu (Ctrl / Alt / Shift + kláves alebo funkčný kláves).",
            "Túto kombináciu klávesov už používa iná aplikácia. Vyberte inú.",
            "Vymazať", "Zrušiť", "Zvislá poloha textu", "Nahor", "Nadol", "Obnoviť",
        },
        ["da_dk"] = new[]
        {
            "Vis widget", "Genvejstast til vis/skjul", "Ingen",
            "Tryk på tastekombinationen til at vise og skjule widgetten (Ctrl / Alt / Skift + tast eller en funktionstast).",
            "Denne tastekombination bruges allerede af en anden app. Vælg en anden.",
            "Ryd", "Annuller", "Tekstens lodrette placering", "Op", "Ned", "Nulstil",
        },
        ["no_no"] = new[]
        {
            "Vis widget", "Hurtigtast for vis/skjul", "Ingen",
            "Trykk tastekombinasjonen for å vise og skjule widgeten (Ctrl / Alt / Shift + tast eller en funksjonstast).",
            "Denne tastekombinasjonen brukes allerede av en annen app. Velg en annen.",
            "Fjern", "Avbryt", "Tekstens loddrette plassering", "Opp", "Ned", "Tilbakestill",
        },
        ["sv_se"] = new[]
        {
            "Visa widget", "Snabbtangent för visa/dölj", "Ingen",
            "Tryck på tangentkombinationen för att visa och dölja widgeten (Ctrl / Alt / Skift + tangent eller en funktionstangent).",
            "Den här tangentkombinationen används redan av en annan app. Välj en annan.",
            "Rensa", "Avbryt", "Textens lodräta position", "Upp", "Ned", "Återställ",
        },
        ["fi_fi"] = new[]
        {
            "Näytä widget", "Pikanäppäin näytä/piilota", "Ei mitään",
            "Paina näppäinyhdistelmää, jolla widget näytetään ja piilotetaan (Ctrl / Alt / Vaihto + näppäin tai toimintonäppäin).",
            "Toinen sovellus käyttää jo tätä näppäinyhdistelmää. Valitse toinen.",
            "Tyhjennä", "Peruuta", "Tekstin pystysijainti", "Ylös", "Alas", "Palauta",
        },
        ["et_ee"] = new[]
        {
            "Näita vidinat", "Kuva/peida kiirklahv", "Puudub",
            "Vajuta klahvikombinatsiooni, millega vidinat kuvada ja peita (Ctrl / Alt / Shift + klahv või funktsiooniklahv).",
            "Seda klahvikombinatsiooni kasutab juba mõni teine rakendus. Vali muu.",
            "Tühjenda", "Loobu", "Teksti kõrgusasend", "Üles", "Alla", "Lähtesta",
        },
        ["lv_lv"] = new[]
        {
            "Rādīt logrīku", "Karstais taustiņš rādīšanai/paslēpšanai", "Nav",
            "Nospiediet taustiņu kombināciju logrīka rādīšanai un paslēpšanai (Ctrl / Alt / Shift + taustiņš vai funkciju taustiņš).",
            "Šo taustiņu kombināciju jau izmanto cita lietotne. Lūdzu, izvēlieties citu.",
            "Notīrīt", "Atcelt", "Teksta vertikālais novietojums", "Uz augšu", "Uz leju", "Atiestatīt",
        },
        ["lt_lt"] = new[]
        {
            "Rodyti valdiklį", "Rodymo/slėpimo spartusis klavišas", "Nėra",
            "Paspauskite klavišų derinį valdikliui rodyti ir slėpti (Ctrl / Alt / Shift + klavišas arba funkcinis klavišas).",
            "Šį klavišų derinį jau naudoja kita programa. Pasirinkite kitą.",
            "Išvalyti", "Atšaukti", "Teksto vertikali padėtis", "Aukštyn", "Žemyn", "Atkurti",
        },
        ["pl_pl"] = new[]
        {
            "Pokazuj widżet", "Skrót pokazywania/ukrywania", "Brak",
            "Naciśnij kombinację klawiszy do pokazywania i ukrywania widżetu (Ctrl / Alt / Shift + klawisz lub klawisz funkcyjny).",
            "Ta kombinacja klawiszy jest już używana przez inną aplikację. Wybierz inną.",
            "Wyczyść", "Anuluj", "Pionowe położenie tekstu", "W górę", "W dół", "Resetuj",
        },
        ["hr_hr"] = new[]
        {
            "Prikaži widget", "Prečac za prikaz/skrivanje", "Nema",
            "Pritisni kombinaciju tipki za prikaz i skrivanje widgeta (Ctrl / Alt / Shift + tipka ili funkcijska tipka).",
            "Ovu kombinaciju tipki već koristi druga aplikacija. Odaberi drugu.",
            "Očisti", "Odustani", "Okomiti položaj teksta", "Gore", "Dolje", "Vrati na zadano",
        },
        ["sr_sp"] = new[]
        {
            "Prikaži vidžet", "Prečica za prikaz/skrivanje", "Nema",
            "Pritisnite kombinaciju tastera za prikaz i skrivanje vidžeta (Ctrl / Alt / Shift + taster ili funkcijski taster).",
            "Ovu kombinaciju tastera već koristi druga aplikacija. Izaberite drugu.",
            "Obriši", "Otkaži", "Vertikalni položaj teksta", "Gore", "Dole", "Resetuj",
        },
        ["sr_sr"] = new[]
        {
            "Прикажи виџет", "Пречица за приказ/скривање", "Нема",
            "Притисните комбинацију тастера за приказ и скривање виџета (Ctrl / Alt / Shift + тастер или функцијски тастер).",
            "Ову комбинацију тастера већ користи друга апликација. Изаберите другу.",
            "Обриши", "Откажи", "Вертикални положај текста", "Горе", "Доле", "Ресетуј",
        },
        ["sl_sl"] = new[]
        {
            "Prikaži pripomoček", "Bližnjica za prikaz/skrivanje", "Brez",
            "Pritisnite kombinacijo tipk za prikaz in skrivanje pripomočka (Ctrl / Alt / Shift + tipka ali funkcijska tipka).",
            "To kombinacijo tipk že uporablja drug program. Izberite drugo.",
            "Počisti", "Prekliči", "Navpični položaj besedila", "Gor", "Dol", "Ponastavi",
        },
        ["mk_mk"] = new[]
        {
            "Прикажи виџет", "Кратенка за прикажување/сокривање", "Нема",
            "Притиснете комбинација на копчиња за прикажување и сокривање на виџетот (Ctrl / Alt / Shift + копче или функциско копче).",
            "Оваа комбинација на копчиња веќе ја користи друга апликација. Изберете друга.",
            "Исчисти", "Откажи", "Вертикална положба на текстот", "Нагоре", "Надолу", "Ресетирај",
        },
        ["el_gr"] = new[]
        {
            "Εμφάνιση γραφικού στοιχείου", "Πλήκτρο συντόμευσης εμφάνισης/απόκρυψης", "Κανένα",
            "Πατήστε τον συνδυασμό πλήκτρων για εμφάνιση και απόκρυψη του γραφικού στοιχείου (Ctrl / Alt / Shift + πλήκτρο ή ένα πλήκτρο λειτουργίας).",
            "Αυτός ο συνδυασμός πλήκτρων χρησιμοποιείται ήδη από άλλη εφαρμογή. Επιλέξτε άλλον.",
            "Απαλοιφή", "Ακύρωση", "Κατακόρυφη θέση κειμένου", "Πάνω", "Κάτω", "Επαναφορά",
        },
        ["hu_hu"] = new[]
        {
            "Widget megjelenítése", "Megjelenítés/elrejtés gyorsbillentyű", "Nincs",
            "Nyomd le a widget megjelenítéséhez és elrejtéséhez használt billentyűkombinációt (Ctrl / Alt / Shift + billentyű vagy egy funkcióbillentyű).",
            "Ezt a billentyűkombinációt már egy másik alkalmazás használja. Válassz másikat.",
            "Törlés", "Mégse", "Szöveg függőleges helyzete", "Fel", "Le", "Visszaállítás",
        },
        ["ro_ro"] = new[]
        {
            "Afișează widgetul", "Tastă rapidă afișare/ascundere", "Niciuna",
            "Apasă combinația de taste pentru afișarea și ascunderea widgetului (Ctrl / Alt / Shift + tastă sau o tastă funcțională).",
            "Această combinație de taste este deja folosită de altă aplicație. Alege alta.",
            "Șterge", "Anulează", "Poziția verticală a textului", "Sus", "Jos", "Resetează",
        },
        ["nl_nl"] = new[]
        {
            "Widget tonen", "Sneltoets tonen/verbergen", "Geen",
            "Druk op de toetsencombinatie om de widget te tonen en te verbergen (Ctrl / Alt / Shift + toets, of een functietoets).",
            "Deze toetsencombinatie wordt al door een andere app gebruikt. Kies een andere.",
            "Wissen", "Annuleren", "Verticale tekstpositie", "Omhoog", "Omlaag", "Herstellen",
        },
        ["tr_tr"] = new[]
        {
            "Widget’ı göster", "Göster/gizle kısayol tuşu", "Yok",
            "Widget’ı göstermek ve gizlemek için tuş kombinasyonuna basın (Ctrl / Alt / Shift + tuş veya bir işlev tuşu).",
            "Bu tuş kombinasyonu başka bir uygulama tarafından kullanılıyor. Lütfen başka birini seçin.",
            "Temizle", "İptal", "Metnin dikey konumu", "Yukarı", "Aşağı", "Sıfırla",
        },
        ["ka_ge"] = new[]
        {
            "ვიჯეტის ჩვენება", "ჩვენება/დამალვის ცხელი კლავიში", "არცერთი",
            "დააჭირეთ კლავიშების კომბინაციას ვიჯეტის საჩვენებლად და დასამალად (Ctrl / Alt / Shift + კლავიში ან ფუნქციური კლავიში).",
            "ამ კლავიშების კომბინაციას უკვე იყენებს სხვა აპი. აირჩიეთ სხვა.",
            "გასუფთავება", "გაუქმება", "ტექსტის ვერტიკალური მდებარეობა", "ზემოთ", "ქვემოთ", "ჩამოყრა",
        },
        ["eu_es"] = new[]
        {
            "Erakutsi widgeta", "Erakutsi/ezkutatu laster-tekla", "Bat ere ez",
            "Sakatu widgeta erakutsi eta ezkutatzeko tekla-konbinazioa (Ctrl / Alt / Shift + tekla, edo funtzio-tekla bat).",
            "Beste aplikazio batek erabiltzen du dagoeneko tekla-konbinazio hau. Aukeratu beste bat.",
            "Garbitu", "Utzi", "Testuaren posizio bertikala", "Gora", "Behera", "Berrezarri",
        },
        ["gl_es"] = new[]
        {
            "Mostrar o widget", "Atallo para mostrar/agochar", "Ningún",
            "Preme a combinación de teclas para mostrar e agochar o widget (Ctrl / Alt / Maiús + tecla, ou unha tecla de función).",
            "Outra aplicación xa usa esta combinación de teclas. Escolle outra.",
            "Borrar", "Cancelar", "Posición vertical do texto", "Subir", "Baixar", "Restablecer",
        },
        ["ko_kr"] = new[]
        {
            "위젯 표시", "표시/숨기기 단축키", "없음",
            "위젯을 표시하거나 숨길 때 사용할 키 조합을 누르세요(Ctrl / Alt / Shift + 키 또는 기능 키).",
            "이 키 조합은 이미 다른 앱에서 사용 중입니다. 다른 조합을 선택하세요.",
            "지우기", "취소", "텍스트 세로 위치", "위로", "아래로", "초기화",
        },
        ["zh_cn"] = new[]
        {
            "显示小组件", "显示/隐藏快捷键", "无",
            "请按下用于显示和隐藏小组件的组合键（Ctrl / Alt / Shift + 按键，或功能键）。",
            "此组合键已被其他应用占用，请选择其他组合。",
            "清除", "取消", "文字垂直位置", "上移", "下移", "重置",
        },
        ["zh_tw"] = new[]
        {
            "顯示小工具", "顯示/隱藏快速鍵", "無",
            "請按下用來顯示和隱藏小工具的按鍵組合（Ctrl / Alt / Shift + 按鍵，或功能鍵）。",
            "此按鍵組合已被其他應用程式使用，請選擇其他組合。",
            "清除", "取消", "文字垂直位置", "上移", "下移", "重設",
        },
        ["vi_vn"] = new[]
        {
            "Hiển thị widget", "Phím tắt hiện/ẩn", "Không có",
            "Nhấn tổ hợp phím dùng để hiện và ẩn widget (Ctrl / Alt / Shift + phím, hoặc một phím chức năng).",
            "Tổ hợp phím này đã được ứng dụng khác sử dụng. Vui lòng chọn tổ hợp khác.",
            "Xóa", "Hủy", "Vị trí dọc của chữ", "Lên", "Xuống", "Đặt lại",
        },
    };
}
