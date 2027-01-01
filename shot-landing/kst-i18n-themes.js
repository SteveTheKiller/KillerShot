/* KillerShot 2.1.0 has eleven themes: Blood, Greed and Cyanotic are one, Bruised, and Malaise and Ectoplasm are colors of Delirium. This changes the number in
   the older translations and the caption of picture 02. English stands in the pages and in kst-i18n.js.
   {bruised} becomes what the theme menu calls that theme. Load after the other kst-i18n files and before kst.js. */
(function () {
  'use strict';
  if (typeof I18N === 'undefined') return;
  // [the number before, the number now, the caption]
  var texts = {
    ru: ["Пятнадцать", "Одиннадцать", "Тема {bruised} с синим акцентом: сетка по коллекциям, фотокарусель сверху."],
    uk: ["П'ятнадцять", "Одинадцять", "Тема {bruised} із синім акцентом: сітка за колекціями, фотокарусель угорі."],
    it: ["Quindici", "Undici", "Tema {bruised} con accento blu: la griglia per raccolta, con il carosello di foto in alto."],
    hu: ["Tizenöt", "Tizenegy", "{bruised} téma kék kiemeléssel: rács gyűjteményenként, felül a fotókörhintával."],
    pl: ["Piętnaście", "Jedenaście", "Motyw {bruised} z niebieskim akcentem: siatka według kolekcji, z karuzelą zdjęć u góry."],
    cs: ["Patnáct", "Jedenáct", "Motiv {bruised} s modrým akcentem: mřížka podle kolekcí, s fotokolotočem nahoře."],
    es: ["Quince", "Once", "Tema {bruised} con acento azul: la cuadrícula por colección, con el carrusel de fotos arriba."],
    de: ["Fünfzehn", "Elf", "Design {bruised} mit blauer Akzentfarbe: das Raster nach Sammlung, mit dem Fotokarussell oben."],
    fr: ["Quinze", "Onze", "Thème {bruised} avec un accent bleu : la grille par collection, avec le carrousel de photos en haut."],
    tr: ["on beş", "on bir", "Mavi vurgulu {bruised} teması: koleksiyona göre ızgara, fotoğraf karuseli üstte."],
    zh: ["15", "11", "{bruised} 主題搭配藍色強調色：依集合排列的格狀檢視，相片輪播在上方。"],
    "zh-cn": ["15", "11", "{bruised} 主题搭配蓝色强调色：按集合排列的网格视图，照片轮播在上方。"],
    bn: ["পনেরোটি", "এগারোটি", "নীল অ্যাকসেন্টসহ {bruised} থিম: সংগ্রহ অনুযায়ী গ্রিড, উপরে ফটো ক্যারোসেল।"],
    ja: ["15", "11", "{bruised} テーマと青のアクセント：コレクションごとのグリッド。フォトカルーセルは上部。"],
    kk: ["Он бес", "Он бір", "Көк акцентті {bruised} тақырыбы: жинақтар бойынша тор, фотокарусель жоғарыда."],
    vi: ["Mười lăm", "Mười một", "Giao diện {bruised} với màu nhấn xanh dương: dạng lưới theo bộ sưu tập, băng chuyền ảnh ở phía trên."],
    nb: ["Femten", "Elleve", "Temaet {bruised} med blå aksent: rutenettet etter samling, med fotokarusellen øverst."],
    pt: ["Quinze", "Onze", "Tema {bruised} com destaque azul: a grade por coleção, com o carrossel de fotos no topo."],
    sl: ["Petnajst", "Enajst", "Tema {bruised} z modrim poudarkom: mreža po zbirkah, s fotovrtiljakom na vrhu."],
    sv: ["Femton", "Elva", "Temat {bruised} med blå accent: rutnätet per samling, med fotokarusellen överst."],
    ko: ["15", "11", "파랑 강조색의 {bruised} 테마: 컬렉션별 격자, 위쪽에 사진 캐러셀."],
    ar: ["خمس عشرة", "إحدى عشرة", "سمة {bruised} بلون تمييز أزرق: الشبكة حسب المجموعة، مع شريط الصور الدوّار في الأعلى."],
    fa: ["پانزده", "یازده", "طرح زمینه {bruised} با رنگ تأکید آبی: شبکه بر اساس مجموعه، با چرخ‌فلک عکس در بالا."],
    he: ["חמש עשרה", "אחת עשרה", "ערכת נושא {bruised} עם הדגשה כחולה: הרשת לפי אוסף, עם קרוסלת התמונות בחלק העליון."],
    hi: ["पंद्रह", "ग्यारह", "नीले एक्सेंट के साथ {bruised} थीम: संग्रह के हिसाब से ग्रिड, ऊपर फ़ोटो कैरोसेल के साथ।"],
    id: ["Lima belas", "Sebelas", "Tema {bruised} dengan aksen biru: kisi menurut koleksi, dengan karusel foto di bagian atas."],
    ur: ["پندرہ", "گیارہ", "نیلے ایکسنٹ کے ساتھ {bruised} تھیم: مجموعے کے لحاظ سے گرڈ، اوپر فوٹو کیروسل کے ساتھ۔"],
    nl: ["Vijftien", "Elf", "Thema {bruised} met een blauwe accentkleur: het raster per verzameling, met de fotocarrousel bovenaan."],
    th: ["สิบห้า", "สิบเอ็ด", "ธีม {bruised} กับสีเน้นน้ำเงิน: ตารางแยกตามคอลเลกชัน โดยมีภาพหมุนอยู่ด้านบน"]
  };
  // The theme's name, the same as in the app.
  var names = {
    ru: "Синяк", uk: "Синець", it: "Livido", hu: "Zúzódás", pl: "Siniak", cs: "Pohmožděný", es: "Amoratado", de: "Bluterguss",
    fr: "Meurtri", tr: "Morluk", zh: "瘀青", "zh-cn": "淤青", bn: "কালশিটে", ja: "ブルーズド", kk: "Көгерген", vi: "Bầm tím",
    nb: "Blåmerke", pt: "Hematoma", sl: "Modrica", sv: "Blåmärke", ko: "멍", ar: "الكدمات", fa: "کبودی", he: "חבול",
    hi: "चोटिल", id: "Memar", ur: "چوٹ زدہ", nl: "Gekneusd", th: "ฟกช้ำ"
  };
  // Most themes come in eight colors, not only the neutral ones: [the words before, the words now].
  var most = {
    ru: ["для нейтральных тем", "для большинства тем"], uk: ["для нейтральних тем", "для більшості тем"],
    it: ["sui temi neutri", "sulla maggior parte dei temi"], hu: ["a semleges témákhoz", "a legtöbb témához"],
    pl: ["w motywach neutralnych", "w większości motywów"], cs: ["u neutrálních motivů", "u většiny motivů"],
    es: ["en los temas neutros", "en la mayoría de los temas"], de: ["für die neutralen Themes", "für die meisten Themes"],
    fr: ["sur les thèmes neutres", "sur la plupart des thèmes"], tr: ["nötr temalarda", "temaların çoğunda"],
    zh: ["中性佈景主題提供", "多數佈景主題提供"], "zh-cn": ["中性主题提供", "多数主题提供"],
    bn: ["নিউট্রাল থিমগুলোতে", "বেশিরভাগ থিমে"], ja: ["ニュートラル系テーマで", "多くのテーマで"],
    kk: ["бейтарап тақырыптар үшін", "тақырыптардың көбі үшін"], vi: ["trên các giao diện trung tính", "trên phần lớn giao diện"],
    nb: ["på de nøytrale temaene", "på de fleste temaene"], pt: ["nos temas neutros", "na maioria dos temas"],
    sl: ["za nevtralne teme", "za večino tem"], sv: ["på de neutrala temana", "på de flesta temana"],
    ko: ["중립 테마에서", "대부분의 테마에서"], ar: ["على السمات المحايدة", "على معظم السمات"],
    fa: ["برای طرح‌های خنثی", "برای بیشتر طرح‌ها"], he: ["בערכות הנייטרליות", "ברוב הערכות"],
    hi: ["न्यूट्रल थीम पर", "ज़्यादातर थीम पर"], id: ["pada tema netral", "pada sebagian besar tema"],
    ur: ["غیر جانبدار تھیمز پر", "زیادہ تر تھیمز پر"], nl: ["op de neutrale thema's", "op de meeste thema's"],
    th: ["บนธีมโทนกลาง", "บนธีมส่วนใหญ่"]
  };
  Object.keys(texts).forEach(function (locale) {
    var text = I18N[locale], now = texts[locale];
    if (!text) return;
    text.ui_theme_bruised = names[locale];
    if (text.f_themes_d) text.f_themes_d = text.f_themes_d.replace(now[0], now[1]).replace(most[locale][0], most[locale][1]);
    text.shot_grid_collection = now[2].replace('{bruised}', names[locale]);
  });
}());
