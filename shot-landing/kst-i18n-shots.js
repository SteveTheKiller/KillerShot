/* Captions of the scene pictures, in every language but English, which stands in index.html.
   {ectoplasm} becomes what the theme menu calls that theme. Load after kst-i18n-scenes.js. */
(function () {
  'use strict';
  if (typeof I18N === 'undefined') return;
  var keys = ["shot_scene_cutout", "shot_scene_circle", "shot_scene_headline", "shot_scene_pair", "shot_scene_layouts"];
  var texts = {
  "ru": [
      "Тёмная тема с бирюзовым акцентом: изображение с веб-камеры с убранным фоном перед окном KillerPDF.",
      "Тёмная тема с бирюзовым акцентом: веб-камера в круге с размытым фоном.",
      "Светлая тема с розовым акцентом: бирюзовый заголовок поверх сцены и открытая палитра цветов.",
      "Тема 98SE: два изображения с рамками рядом, над ними заголовок с обводкой.",
      "Тема «{ectoplasm}»: карточка новой сцены с шестью готовыми макетами."
  ],
  "it": [
      "Tema Scuro con accento verde acqua: la webcam con lo sfondo rimosso davanti a una finestra di KillerPDF.",
      "Tema Scuro con accento verde acqua: la webcam in un cerchio con lo sfondo sfocato.",
      "Tema Chiaro con accento rosa: un titolo turchese sopra una scena, con il selettore dei colori aperto.",
      "Tema 98SE: due immagini affiancate con un bordo, sotto un titolo con contorno.",
      "Tema {ectoplasm}: la scheda Nuova scena con i suoi sei layout pronti."
  ],
  "hu": [
      "Sötét téma türkiz kiemelőszínnel: a webkamera képe eltávolított háttérrel egy KillerPDF-ablak előtt.",
      "Sötét téma türkiz kiemelőszínnel: a webkamera egy körben, elmosott háttérrel.",
      "Világos téma rózsaszín kiemelőszínnel: türkiz címsor egy jelenet fölött, megnyitott színválasztóval.",
      "98SE téma: két keretes kép egymás mellett, fölöttük körvonalas címsor.",
      "{ectoplasm} téma: az Új jelenet kártya a hat kész elrendezéssel."
  ],
  "pl": [
      "Ciemny motyw z turkusowym akcentem: obraz z kamery z usuniętym tłem przed oknem KillerPDF.",
      "Ciemny motyw z turkusowym akcentem: kamera w kole z rozmytym tłem.",
      "Jasny motyw z różowym akcentem: turkusowy nagłówek nad sceną i otwarty wybór koloru.",
      "Motyw 98SE: dwa obrazy z obramowaniem obok siebie, nad nimi nagłówek z konturem.",
      "Motyw {ectoplasm}: karta Nowa scena z sześcioma gotowymi układami."
  ],
  "cs": [
      "Tmavý motiv s tyrkysovým zvýrazněním: obraz z webkamery s odstraněným pozadím před oknem KillerPDF.",
      "Tmavý motiv s tyrkysovým zvýrazněním: webkamera v kruhu s rozostřeným pozadím.",
      "Světlý motiv s růžovým zvýrazněním: tyrkysový nadpis přes scénu s otevřeným výběrem barvy.",
      "Motiv 98SE: dva obrázky s okrajem vedle sebe, nad nimi nadpis s obrysem.",
      "Motiv {ectoplasm}: karta Nová scéna se šesti hotovými rozloženími."
  ],
  "es": [
      "Tema Oscuro con acento turquesa: la cámara web sin fondo delante de una ventana de KillerPDF.",
      "Tema Oscuro con acento turquesa: la cámara web en un círculo con el fondo desenfocado.",
      "Tema Claro con acento rosa: un título turquesa sobre una escena, con el selector de color abierto.",
      "Tema 98SE: dos imágenes con borde lado a lado, bajo un título con contorno.",
      "Tema {ectoplasm}: la tarjeta Nueva escena con sus seis diseños listos para usar."
  ],
  "de": [
      "Dunkles Design mit türkisem Akzent: das Webcam-Bild mit entferntem Hintergrund vor einem KillerPDF-Fenster.",
      "Dunkles Design mit türkisem Akzent: die Webcam in einem Kreis mit weichgezeichnetem Hintergrund.",
      "Helles Design mit rosa Akzent: eine türkise Überschrift über einer Szene, dazu die geöffnete Farbauswahl.",
      "Design 98SE: zwei Bilder mit Rahmen nebeneinander, darüber eine Überschrift mit Kontur.",
      "Design {ectoplasm}: die Karte Neue Szene mit ihren sechs fertigen Layouts."
  ],
  "fr": [
      "Thème Sombre avec accent turquoise : la webcam sans son arrière-plan devant une fenêtre de KillerPDF.",
      "Thème Sombre avec accent turquoise : la webcam dans un cercle avec l'arrière-plan flouté.",
      "Thème Clair avec accent rose : un titre turquoise sur une scène, avec le sélecteur de couleur ouvert.",
      "Thème 98SE : deux images avec bordure côte à côte, sous un titre avec contour.",
      "Thème {ectoplasm} : la carte Nouvelle scène avec ses six dispositions prêtes à l'emploi."
  ],
  "tr": [
      "Turkuaz vurgulu Koyu tema: arka planı kaldırılmış web kamerası görüntüsü, KillerPDF penceresinin önünde.",
      "Turkuaz vurgulu Koyu tema: arka planı bulanık web kamerası bir dairenin içinde.",
      "Pembe vurgulu Açık tema: bir sahnenin üzerinde turkuaz bir başlık ve açık renk seçici.",
      "98SE teması: yan yana iki kenarlıklı resim, üstlerinde dış çizgili bir başlık.",
      "{ectoplasm} teması: altı hazır düzeniyle Yeni sahne kartı."
  ],
  "zh": [
      "藍綠色強調色的深色主題：移除背景的網路攝影機畫面，後方是 KillerPDF 視窗。",
      "藍綠色強調色的深色主題：圓形的網路攝影機畫面與模糊的背景。",
      "粉紅色強調色的淺色主題：場景上的藍綠色標題，並開著色彩選擇器。",
      "98SE 主題：兩張帶邊框的圖片並排，上方是有外框的標題。",
      "{ectoplasm}主題：新增場景卡片與六種現成版面。"
  ],
  "zh-cn": [
      "青色强调色的深色主题：移除背景的摄像头画面，后方是 KillerPDF 窗口。",
      "青色强调色的深色主题：圆形的摄像头画面与模糊的背景。",
      "粉色强调色的浅色主题：场景上的青绿色标题，并开着颜色选择器。",
      "98SE 主题：两张带边框的图片并排，上方是带描边的标题。",
      "{ectoplasm}主题：新建场景卡片与六种现成布局。"
  ],
  "bn": [
      "নীলাভ সবুজ অ্যাকসেন্টসহ অন্ধকার থিম: পটভূমি মুছে ফেলা ওয়েবক্যামের ছবি, পেছনে KillerPDF উইন্ডো।",
      "নীলাভ সবুজ অ্যাকসেন্টসহ অন্ধকার থিম: ঝাপসা পটভূমিসহ বৃত্তের মধ্যে ওয়েবক্যাম।",
      "গোলাপি অ্যাকসেন্টসহ হালকা থিম: দৃশ্যের ওপর একটি ফিরোজা শিরোনাম, আর রং বাছাইয়ের উইন্ডো খোলা।",
      "98SE থিম: বর্ডারসহ দুটি ছবি পাশাপাশি, ওপরে রূপরেখা দেওয়া শিরোনাম।",
      "{ectoplasm} থিম: ছয়টি তৈরি লেআউটসহ নতুন দৃশ্য কার্ড।"
  ],
  "ja": [
      "ティールのアクセントのダークテーマ: 背景を消した Web カメラの映像と、その後ろの KillerPDF のウィンドウ。",
      "ティールのアクセントのダークテーマ: 背景をぼかした円形の Web カメラ。",
      "ピンクのアクセントのライトテーマ: シーンに重ねたターコイズ色の見出しと、開いたカラーピッカー。",
      "98SE テーマ: 枠線付きの画像を 2 枚左右に並べ、上に縁取りの見出し。",
      "{ectoplasm} テーマ: 6 種類のレイアウトが並ぶ「新しいシーン」カード。"
  ],
  "kk": [
      "Көкшіл жасыл акцентті Қараңғы тақырып: фоны алынған веб-камера бейнесі KillerPDF терезесінің алдында.",
      "Көкшіл жасыл акцентті Қараңғы тақырып: фоны бұлыңғыр веб-камера шеңбер ішінде.",
      "Қызғылт акцентті Ашық тақырып: көрініс үстіндегі көгілдір тақырыпша және ашық түс таңдағыш.",
      "98SE тақырыбы: жиегі бар екі сурет қатар тұр, үстінде контуры бар тақырыпша.",
      "{ectoplasm} тақырыбы: алты дайын орналасуы бар «Жаңа көрініс» картасы."
  ],
  "vi": [
      "Chủ đề Tối với màu nhấn xanh lam ngọc: hình webcam đã xóa nền, đứng trước cửa sổ KillerPDF.",
      "Chủ đề Tối với màu nhấn xanh lam ngọc: webcam trong hình tròn với nền được làm mờ.",
      "Chủ đề Sáng với màu nhấn hồng: dòng tiêu đề màu ngọc lam trên một cảnh, với bảng chọn màu đang mở.",
      "Chủ đề 98SE: hai ảnh có viền đặt cạnh nhau, bên trên là tiêu đề có viền chữ.",
      "Chủ đề {ectoplasm}: thẻ Cảnh mới với sáu bố cục có sẵn."
  ],
  "uk": [
      "Темна тема з бірюзовим акцентом: зображення з веб-камери з прибраним фоном перед вікном KillerPDF.",
      "Темна тема з бірюзовим акцентом: веб-камера в колі з розмитим фоном.",
      "Світла тема з рожевим акцентом: бірюзовий заголовок поверх сцени й відкрита палітра кольорів.",
      "Тема 98SE: два зображення з рамками поруч, над ними заголовок з обведенням.",
      "Тема «{ectoplasm}»: картка нової сцени із шістьма готовими макетами."
  ],
  "nb": [
      "Mørkt tema med blågrønn aksent: webkamerabildet med bakgrunnen fjernet foran et KillerPDF-vindu.",
      "Mørkt tema med blågrønn aksent: webkameraet i en sirkel med uskarp bakgrunn.",
      "Lyst tema med rosa aksent: en turkis overskrift over en scene, med fargevelgeren åpen.",
      "Temaet 98SE: to bilder med ramme side ved side, under en overskrift med omriss.",
      "Temaet {ectoplasm}: kortet Ny scene med de seks ferdige oppsettene."
  ],
  "pt": [
      "Tema Escuro com destaque azul-petróleo: a webcam com o fundo removido na frente de uma janela do KillerPDF.",
      "Tema Escuro com destaque azul-petróleo: a webcam em um círculo com o fundo desfocado.",
      "Tema Claro com destaque rosa: um título turquesa sobre uma cena, com o seletor de cores aberto.",
      "Tema 98SE: duas imagens com borda lado a lado, abaixo de um título com contorno.",
      "Tema {ectoplasm}: o cartão Nova cena com seus seis layouts prontos."
  ],
  "sl": [
      "Temna tema z modrozelenim poudarkom: slika spletne kamere z odstranjenim ozadjem pred oknom KillerPDF.",
      "Temna tema z modrozelenim poudarkom: spletna kamera v krogu z zamegljenim ozadjem.",
      "Svetla tema z rožnatim poudarkom: turkizen naslov čez prizor in odprt izbirnik barv.",
      "Tema 98SE: dve sliki z obrobo druga ob drugi, nad njima naslov z obrisom.",
      "Tema {ectoplasm}: kartica Nov prizor s šestimi pripravljenimi postavitvami."
  ],
  "ko": [
      "청록 강조색의 어둡게 테마: 배경을 없앤 웹캠 화면과 그 뒤의 KillerPDF 창.",
      "청록 강조색의 어둡게 테마: 배경을 흐리게 한 원형 웹캠.",
      "분홍 강조색의 밝게 테마: 장면 위의 청록색 제목과 열려 있는 색 선택기.",
      "98SE 테마: 테두리가 있는 이미지 두 장이 나란히 있고, 그 위에 윤곽선이 있는 제목.",
      "{ectoplasm} 테마: 준비된 레이아웃 여섯 가지가 있는 새 장면 카드."
  ],
  "sv": [
      "Mörkt tema med blågrön accent: webbkamerabilden med bakgrunden borttagen framför ett KillerPDF-fönster.",
      "Mörkt tema med blågrön accent: webbkameran i en cirkel med oskarp bakgrund.",
      "Ljust tema med rosa accent: en turkos rubrik över en scen, med färgväljaren öppen.",
      "98SE-tema: två bilder med ram sida vid sida, under en rubrik med kontur.",
      "Temat {ectoplasm}: kortet Ny scen med sina sex färdiga layouter."
  ],
  "ar": [
      "السمة الداكنة بلون تمييز أزرق مخضر: صورة كاميرا الويب بعد إزالة خلفيتها أمام نافذة KillerPDF.",
      "السمة الداكنة بلون تمييز أزرق مخضر: كاميرا الويب داخل دائرة بخلفية مموّهة.",
      "السمة الفاتحة بلون تمييز وردي: عنوان فيروزي فوق مشهد، ومنتقي الألوان مفتوح.",
      "سمة 98SE: صورتان بحدود جنبًا إلى جنب، وفوقهما عنوان بحدود للحروف.",
      "سمة {ectoplasm}: بطاقة مشهد جديد بتخطيطاتها الستة الجاهزة."
  ],
  "he": [
      "ערכת נושא כהה עם הדגשה בטורקיז: תמונת מצלמת הרשת שהרקע שלה הוסר לפני חלון של KillerPDF.",
      "ערכת נושא כהה עם הדגשה בטורקיז: מצלמת הרשת בתוך עיגול עם רקע מטושטש.",
      "ערכת נושא בהירה עם הדגשה בוורוד: כותרת בטורקיז מעל סצנה, ובורר הצבעים פתוח.",
      "ערכת נושא 98SE: שתי תמונות עם מסגרת זו לצד זו, ומעליהן כותרת עם קו מתאר.",
      "ערכת הנושא {ectoplasm}: כרטיס הסצנה החדשה עם שש הפריסות המוכנות שלו."
  ],
  "fa": [
      "طرح زمینه تیره با رنگ تأکید سبز‌آبی: تصویر وب‌کم با پس‌زمینه حذف‌شده جلوی پنجره KillerPDF.",
      "طرح زمینه تیره با رنگ تأکید سبز‌آبی: وب‌کم درون یک دایره با پس‌زمینه تار.",
      "طرح زمینه روشن با رنگ تأکید صورتی: یک عنوان فیروزه‌ای روی صحنه، با انتخابگر رنگ باز.",
      "طرح زمینه 98SE: دو تصویر حاشیه‌دار کنار هم، زیر یک عنوان با دورخط.",
      "طرح زمینه {ectoplasm}: کارت صحنه جدید با شش چیدمان آماده."
  ],
  "ur": [
      "ٹیل ایکسنٹ کے ساتھ گہرا تھیم: پس منظر ہٹی ہوئی ویب کیم کی تصویر، پیچھے KillerPDF کی ونڈو۔",
      "ٹیل ایکسنٹ کے ساتھ گہرا تھیم: دھندلے پس منظر کے ساتھ دائرے میں ویب کیم۔",
      "گلابی ایکسنٹ کے ساتھ ہلکا تھیم: منظر کے اوپر فیروزی سرخی، اور رنگ منتخب کرنے کی ونڈو کھلی ہوئی۔",
      "98SE تھیم: بارڈر والی دو تصویریں ساتھ ساتھ، اور ان کے اوپر خاکے والی سرخی۔",
      "{ectoplasm} تھیم: چھ تیار ترتیبوں کے ساتھ نیا منظر کارڈ۔"
  ],
  "hi": [
      "हरे-नीले एक्सेंट के साथ गहरी थीम: पृष्ठभूमि हटाई हुई वेबकैम की तस्वीर, पीछे KillerPDF की विंडो।",
      "हरे-नीले एक्सेंट के साथ गहरी थीम: धुंधली पृष्ठभूमि के साथ गोले में वेबकैम।",
      "गुलाबी एक्सेंट के साथ हल्की थीम: दृश्य के ऊपर फ़िरोज़ी शीर्षक, और रंग चुनने की विंडो खुली हुई।",
      "98SE थीम: बॉर्डर वाले दो चित्र अगल-बगल, और उनके ऊपर रूपरेखा वाला शीर्षक।",
      "{ectoplasm} थीम: छह तैयार लेआउट वाला नया दृश्य कार्ड।"
  ],
  "id": [
      "Tema Gelap dengan aksen hijau kebiruan: gambar webcam dengan latar belakang dihapus di depan jendela KillerPDF.",
      "Tema Gelap dengan aksen hijau kebiruan: webcam dalam lingkaran dengan latar belakang buram.",
      "Tema Terang dengan aksen merah muda: judul pirus di atas sebuah adegan, dengan pemilih warna terbuka.",
      "Tema 98SE: dua gambar berbingkai berdampingan, di bawah judul dengan garis luar.",
      "Tema {ectoplasm}: kartu Adegan baru dengan enam tata letak siap pakai."
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    var text = I18N[locale];
    if (!text) return;
    keys.forEach(function (key, i) {
      text[key] = texts[locale][i].replace('{ectoplasm}', text.ui_theme_ectoplasm);
    });
  });
  // The pictures of KillerShot on Linux: the English text is "KillerShot on Linux, with the album open."
  var onLinux = {
    ru: "KillerShot в Linux с открытым альбомом.", it: "KillerShot su Linux, con l'album aperto.",
    hu: "KillerShot Linuxon, megnyitott albummal.", pl: "KillerShot w systemie Linux z otwartym albumem.",
    cs: "KillerShot v Linuxu s otevřeným albem.", es: "KillerShot en Linux, con el álbum abierto.",
    de: "KillerShot unter Linux mit geöffnetem Album.", fr: "KillerShot sous Linux, avec l'album ouvert.",
    tr: "Linux'ta KillerShot, albüm açık.", zh: "Linux 上的 KillerShot，相簿已開啟。", "zh-cn": "Linux 上的 KillerShot，相册已打开。",
    bn: "Linux-এ KillerShot, অ্যালবাম খোলা।", ja: "Linux 版の KillerShot でアルバムを開いたところ。",
    kk: "Linux жүйесіндегі KillerShot, альбом ашық.", vi: "KillerShot trên Linux, với album đang mở.",
    uk: "KillerShot у Linux з відкритим альбомом.", nb: "KillerShot på Linux med albumet åpent.",
    pt: "KillerShot no Linux, com o álbum aberto.", sl: "KillerShot v Linuxu z odprtim albumom.",
    ko: "Linux에서 앨범을 연 KillerShot.", sv: "KillerShot på Linux med albumet öppet.",
    ar: "‏KillerShot على Linux والألبوم مفتوح.", he: "‏KillerShot ב-Linux עם האלבום פתוח.",
    fa: "‏KillerShot در Linux با آلبوم باز.", ur: "‏Linux پر KillerShot، البم کھلا ہوا۔",
    hi: "Linux पर KillerShot, एल्बम खुला हुआ।", id: "KillerShot di Linux dengan album terbuka.",
    nl: "KillerShot op Linux met het album geopend.", th: "KillerShot บน Linux ขณะเปิดอัลบั้มอยู่"
  };
  Object.keys(onLinux).forEach(function (locale) { if (I18N[locale]) I18N[locale].shot_linux = onLinux[locale]; });
}());
