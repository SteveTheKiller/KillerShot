/* KillerShot 2.1.0 has thirteen themes: Blood, Greed and Cyanotic are one, Bruised, in eight colors. This changes the number in
   the older translations and the caption of picture 02. English stands in the pages and in kst-i18n.js.
   {bruised} becomes what the theme menu calls that theme. Load after the other kst-i18n files and before kst.js. */
(function () {
  'use strict';
  if (typeof I18N === 'undefined') return;
  // [the number before, the number now, the caption]
  var texts = {
    ru: ["Пятнадцать", "Тринадцать", "Тема {bruised} с синим акцентом: сетка по коллекциям, фотокарусель сверху."],
    uk: ["П'ятнадцять", "Тринадцять", "Тема {bruised} із синім акцентом: сітка за колекціями, фотокарусель угорі."],
    it: ["Quindici", "Tredici", "Tema {bruised} con accento blu: la griglia per raccolta, con il carosello di foto in alto."],
    hu: ["Tizenöt", "Tizenhárom", "{bruised} téma kék kiemeléssel: rács gyűjteményenként, felül a fotókörhintával."],
    pl: ["Piętnaście", "Trzynaście", "Motyw {bruised} z niebieskim akcentem: siatka według kolekcji, z karuzelą zdjęć u góry."],
    cs: ["Patnáct", "Třináct", "Motiv {bruised} s modrým akcentem: mřížka podle kolekcí, s fotokolotočem nahoře."],
    es: ["Quince", "Trece", "Tema {bruised} con acento azul: la cuadrícula por colección, con el carrusel de fotos arriba."],
    de: ["Fünfzehn", "Dreizehn", "Design {bruised} mit blauer Akzentfarbe: das Raster nach Sammlung, mit dem Fotokarussell oben."],
    fr: ["Quinze", "Treize", "Thème {bruised} avec un accent bleu : la grille par collection, avec le carrousel de photos en haut."],
    tr: ["on beş", "on üç", "Mavi vurgulu {bruised} teması: koleksiyona göre ızgara, fotoğraf karuseli üstte."],
    zh: ["15", "13", "{bruised} 主題搭配藍色強調色：依集合排列的格狀檢視，相片輪播在上方。"],
    "zh-cn": ["15", "13", "{bruised} 主题搭配蓝色强调色：按集合排列的网格视图，照片轮播在上方。"],
    bn: ["পনেরোটি", "তেরোটি", "নীল অ্যাকসেন্টসহ {bruised} থিম: সংগ্রহ অনুযায়ী গ্রিড, উপরে ফটো ক্যারোসেল।"],
    ja: ["15", "13", "{bruised} テーマと青のアクセント：コレクションごとのグリッド。フォトカルーセルは上部。"],
    kk: ["Он бес", "Он үш", "Көк акцентті {bruised} тақырыбы: жинақтар бойынша тор, фотокарусель жоғарыда."],
    vi: ["Mười lăm", "Mười ba", "Giao diện {bruised} với màu nhấn xanh dương: dạng lưới theo bộ sưu tập, băng chuyền ảnh ở phía trên."],
    nb: ["Femten", "Tretten", "Temaet {bruised} med blå aksent: rutenettet etter samling, med fotokarusellen øverst."],
    pt: ["Quinze", "Treze", "Tema {bruised} com destaque azul: a grade por coleção, com o carrossel de fotos no topo."],
    sl: ["Petnajst", "Trinajst", "Tema {bruised} z modrim poudarkom: mreža po zbirkah, s fotovrtiljakom na vrhu."],
    sv: ["Femton", "Tretton", "Temat {bruised} med blå accent: rutnätet per samling, med fotokarusellen överst."],
    ko: ["15", "13", "파랑 강조색의 {bruised} 테마: 컬렉션별 격자, 위쪽에 사진 캐러셀."],
    ar: ["خمس عشرة", "ثلاث عشرة", "سمة {bruised} بلون تمييز أزرق: الشبكة حسب المجموعة، مع شريط الصور الدوّار في الأعلى."],
    fa: ["پانزده", "سیزده", "طرح زمینه {bruised} با رنگ تأکید آبی: شبکه بر اساس مجموعه، با چرخ‌فلک عکس در بالا."],
    he: ["חמש עשרה", "שלוש עשרה", "ערכת נושא {bruised} עם הדגשה כחולה: הרשת לפי אוסף, עם קרוסלת התמונות בחלק העליון."],
    hi: ["पंद्रह", "तेरह", "नीले एक्सेंट के साथ {bruised} थीम: संग्रह के हिसाब से ग्रिड, ऊपर फ़ोटो कैरोसेल के साथ।"],
    id: ["Lima belas", "Tiga belas", "Tema {bruised} dengan aksen biru: kisi menurut koleksi, dengan karusel foto di bagian atas."],
    ur: ["پندرہ", "تیرہ", "نیلے ایکسنٹ کے ساتھ {bruised} تھیم: مجموعے کے لحاظ سے گرڈ، اوپر فوٹو کیروسل کے ساتھ۔"],
    nl: ["Vijftien", "Dertien", "Thema {bruised} met een blauwe accentkleur: het raster per verzameling, met de fotocarrousel bovenaan."],
    th: ["สิบห้า", "สิบสาม", "ธีม {bruised} กับสีเน้นน้ำเงิน: ตารางแยกตามคอลเลกชัน โดยมีภาพหมุนอยู่ด้านบน"]
  };
  // The theme's name, the same as in the app.
  var names = {
    ru: "Синяк", uk: "Синець", it: "Livido", hu: "Zúzódás", pl: "Siniak", cs: "Pohmožděný", es: "Amoratado", de: "Bluterguss",
    fr: "Meurtri", tr: "Morluk", zh: "瘀青", "zh-cn": "淤青", bn: "কালশিটে", ja: "ブルーズド", kk: "Көгерген", vi: "Bầm tím",
    nb: "Blåmerke", pt: "Hematoma", sl: "Modrica", sv: "Blåmärke", ko: "멍", ar: "الكدمات", fa: "کبودی", he: "חבול",
    hi: "चोटिल", id: "Memar", ur: "چوٹ زدہ", nl: "Gekneusd", th: "ฟกช้ำ"
  };
  Object.keys(texts).forEach(function (locale) {
    var text = I18N[locale], now = texts[locale];
    if (!text) return;
    text.ui_theme_bruised = names[locale];
    if (text.f_themes_d) text.f_themes_d = text.f_themes_d.replace(now[0], now[1]);
    text.shot_grid_collection = now[2].replace('{bruised}', names[locale]);
  });
}());
