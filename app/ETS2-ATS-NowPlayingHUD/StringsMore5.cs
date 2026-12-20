namespace NowPlayingHud;

public static partial class Strings
{
    /// <summary>
    /// Texts from <see cref="T.NonSquareCover"/> on, in enum order: NonSquareCover (submenu), CoverFit, CoverCrop, CoverStretch, CoverCompact.
    /// Languages missing here use <see cref="MoreAlias"/>, then English.
    /// </summary>
    private static readonly Dictionary<string, string[]> More5 = new()
    {
        ["en_us"] = new[] { "Non-square cover art", "Show whole image (blurred margins)", "Crop to a square", "Stretch to a square", "Show whole image (no margins)" },
        ["ja_jp"] = new[] { "正方形でないアートワーク", "そのまま表示（余白を埋める）", "正方形に切り抜く", "正方形に引き伸ばす", "そのまま表示（余白を埋めない）" },
        ["de_de"] = new[] { "Nicht quadratische Cover", "Ganzes Bild anzeigen (unscharfer Rand)", "Quadratisch zuschneiden", "Auf Quadrat strecken", "Ganzes Bild anzeigen (ohne Rand)" },
        ["fr_fr"] = new[] { "Pochettes non carrées", "Afficher l’image entière (marges floues)", "Rogner en carré", "Étirer en carré", "Afficher l’image entière (sans marges)" },
        ["es_es"] = new[] { "Carátulas no cuadradas", "Mostrar la imagen completa (márgenes difuminados)", "Recortar en cuadrado", "Estirar a cuadrado", "Mostrar la imagen completa (sin márgenes)" },
        ["es_la"] = new[] { "Carátulas no cuadradas", "Mostrar la imagen completa (márgenes difuminados)", "Recortar en cuadrado", "Estirar a cuadrado", "Mostrar la imagen completa (sin márgenes)" },
        ["it_it"] = new[] { "Copertine non quadrate", "Mostra l’immagine intera (margini sfocati)", "Ritaglia in un quadrato", "Allunga in un quadrato", "Mostra l’immagine intera (senza margini)" },
        ["pt_br"] = new[] { "Capas não quadradas", "Mostrar a imagem inteira (margens desfocadas)", "Cortar em quadrado", "Esticar para quadrado", "Mostrar a imagem inteira (sem margens)" },
        ["pt_pt"] = new[] { "Capas não quadradas", "Mostrar a imagem inteira (margens desfocadas)", "Recortar em quadrado", "Esticar para quadrado", "Mostrar a imagem inteira (sem margens)" },
        ["ru_ru"] = new[] { "Неквадратные обложки", "Показывать целиком (размытые поля)", "Обрезать до квадрата", "Растянуть до квадрата", "Показывать целиком (без полей)" },
        ["uk_uk"] = new[] { "Неквадратні обкладинки", "Показувати повністю (розмиті поля)", "Обрізати до квадрата", "Розтягнути до квадрата", "Показувати повністю (без полів)" },
        ["bg_bg"] = new[] { "Неквадратни обложки", "Показване на цялото изображение (размазани полета)", "Изрязване до квадрат", "Разтягане до квадрат", "Показване на цялото изображение (без полета)" },
        ["ca_es"] = new[] { "Caràtules no quadrades", "Mostra la imatge sencera (marges desenfocats)", "Retalla en quadrat", "Estira a quadrat", "Mostra la imatge sencera (sense marges)" },
        ["cs_cz"] = new[] { "Nečtvercové obaly", "Zobrazit celý obrázek (rozmazané okraje)", "Oříznout na čtverec", "Roztáhnout na čtverec", "Zobrazit celý obrázek (bez okrajů)" },
        ["sk_sk"] = new[] { "Neštvorcové obaly", "Zobraziť celý obrázok (rozmazané okraje)", "Orezať na štvorec", "Roztiahnuť na štvorec", "Zobraziť celý obrázok (bez okrajov)" },
        ["da_dk"] = new[] { "Covere, der ikke er kvadratiske", "Vis hele billedet (slørede kanter)", "Beskær til kvadrat", "Stræk til kvadrat", "Vis hele billedet (uden kanter)" },
        ["no_no"] = new[] { "Omslag som ikke er kvadratiske", "Vis hele bildet (uskarpe kanter)", "Beskjær til kvadrat", "Strekk til kvadrat", "Vis hele bildet (uten kanter)" },
        ["sv_se"] = new[] { "Omslag som inte är kvadratiska", "Visa hela bilden (suddiga kanter)", "Beskär till kvadrat", "Sträck ut till kvadrat", "Visa hela bilden (utan kanter)" },
        ["fi_fi"] = new[] { "Muut kuin neliön muotoiset kannet", "Näytä koko kuva (sumennetut reunat)", "Rajaa neliöksi", "Venytä neliöksi", "Näytä koko kuva (ilman reunoja)" },
        ["et_ee"] = new[] { "Mitteruudukujulised kaanepildid", "Näita tervet pilti (hägused servad)", "Kärbi ruuduks", "Venita ruuduks", "Näita tervet pilti (ilma servadeta)" },
        ["lv_lv"] = new[] { "Vāciņi, kas nav kvadrātveida", "Rādīt visu attēlu (izpludinātas malas)", "Apgriezt kvadrātā", "Izstiept kvadrātā", "Rādīt visu attēlu (bez malām)" },
        ["lt_lt"] = new[] { "Nekvadratiniai viršeliai", "Rodyti visą vaizdą (sulieti kraštai)", "Apkirpti iki kvadrato", "Ištempti iki kvadrato", "Rodyti visą vaizdą (be kraštų)" },
        ["pl_pl"] = new[] { "Okładki inne niż kwadratowe", "Pokaż cały obraz (rozmyte marginesy)", "Przytnij do kwadratu", "Rozciągnij do kwadratu", "Pokaż cały obraz (bez marginesów)" },
        ["hr_hr"] = new[] { "Omoti koji nisu kvadratni", "Prikaži cijelu sliku (zamućeni rubovi)", "Obreži na kvadrat", "Rastegni na kvadrat", "Prikaži cijelu sliku (bez rubova)" },
        ["sr_sp"] = new[] { "Omoti koji nisu kvadratni", "Prikaži celu sliku (zamućene ivice)", "Iseci na kvadrat", "Razvuci na kvadrat", "Prikaži celu sliku (bez ivica)" },
        ["sr_sr"] = new[] { "Омоти који нису квадратни", "Прикажи целу слику (замућене ивице)", "Исеци на квадрат", "Развуци на квадрат", "Прикажи целу слику (без ивица)" },
        ["sl_sl"] = new[] { "Naslovnice, ki niso kvadratne", "Prikaži celo sliko (zamegljeni robovi)", "Obreži na kvadrat", "Raztegni na kvadrat", "Prikaži celo sliko (brez robov)" },
        ["mk_mk"] = new[] { "Обвивки што не се квадратни", "Прикажи ја целата слика (заматени рабови)", "Исечи на квадрат", "Растегни на квадрат", "Прикажи ја целата слика (без рабови)" },
        ["el_gr"] = new[] { "Μη τετράγωνα εξώφυλλα", "Εμφάνιση ολόκληρης της εικόνας (θολά περιθώρια)", "Περικοπή σε τετράγωνο", "Επέκταση σε τετράγωνο", "Εμφάνιση ολόκληρης της εικόνας (χωρίς περιθώρια)" },
        ["hu_hu"] = new[] { "Nem négyzetes borítók", "Teljes kép megjelenítése (elmosott szélek)", "Négyzetre vágás", "Négyzetre nyújtás", "Teljes kép megjelenítése (szélek nélkül)" },
        ["ro_ro"] = new[] { "Coperți care nu sunt pătrate", "Afișează imaginea întreagă (margini estompate)", "Decupează în pătrat", "Întinde la pătrat", "Afișează imaginea întreagă (fără margini)" },
        ["nl_nl"] = new[] { "Niet-vierkante hoezen", "Hele afbeelding tonen (vervaagde randen)", "Vierkant bijsnijden", "Uitrekken tot vierkant", "Hele afbeelding tonen (zonder randen)" },
        ["tr_tr"] = new[] { "Kare olmayan kapaklar", "Resmin tamamını göster (bulanık kenarlar)", "Kare olarak kırp", "Kareye uzat", "Resmin tamamını göster (kenarsız)" },
        ["ka_ge"] = new[] { "არაკვადრატული ყდები", "სრული სურათის ჩვენება (ბუნდოვანი კიდეები)", "კვადრატად მოჭრა", "კვადრატად გაწელვა", "სრული სურათის ჩვენება (კიდეების გარეშე)" },
        ["eu_es"] = new[] { "Karratuak ez diren azalak", "Erakutsi irudi osoa (ertz lausotuak)", "Moztu karratu gisa", "Luzatu karratu gisa", "Erakutsi irudi osoa (ertzik gabe)" },
        ["gl_es"] = new[] { "Portadas non cadradas", "Mostrar a imaxe completa (marxes desenfocadas)", "Recortar en cadrado", "Estirar a cadrado", "Mostrar a imaxe completa (sen marxes)" },
        ["ko_kr"] = new[] { "정사각형이 아닌 앨범 아트", "전체 이미지 표시 (여백은 흐리게 채움)", "정사각형으로 자르기", "정사각형으로 늘리기", "전체 이미지 표시 (여백 없음)" },
        ["zh_cn"] = new[] { "非正方形封面", "显示完整图片（边缘以模糊填充）", "裁剪为正方形", "拉伸为正方形", "显示完整图片（不留边距）" },
        ["zh_tw"] = new[] { "非正方形封面", "顯示完整圖片（邊緣以模糊填滿）", "裁切為正方形", "拉伸為正方形", "顯示完整圖片（不留邊距）" },
        ["vi_vn"] = new[] { "Ảnh bìa không vuông", "Hiển thị toàn bộ ảnh (lề làm mờ)", "Cắt thành hình vuông", "Kéo giãn thành hình vuông", "Hiển thị toàn bộ ảnh (không có lề)" },
    };
}
