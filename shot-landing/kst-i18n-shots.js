/* Captions of the scene pictures, in every language but English, which stands in index.html.
   {polka} and {ectoplasm} become what the theme menu calls those themes. Load after kst-i18n-scenes.js. */
(function () {
  'use strict';
  if (typeof I18N === 'undefined') return;
  var keys = ["shot_scene_guitar", "shot_scene_cutout", "shot_scene_circle", "shot_scene_headline", "shot_scene_pair", "shot_scene_layouts"];
  var texts = {
  "ru": [
      "Тема «{polka}»: гитарист с убранным фоном перед окном KillerVST.",
      "Тёмная тема с бирюзовым акцентом: изображение с веб-камеры с убранным фоном перед окном KillerPDF.",
      "Тёмная тема с бирюзовым акцентом: веб-камера в круге с размытым фоном, справа её форма, рамка и эффекты.",
      "Тёмная тема с синим акцентом: жёлтый заголовок поверх сцены и открытая палитра цветов.",
      "Тема 98SE: два изображения с рамками рядом, над ними заголовок с обводкой.",
      "Тема «{ectoplasm}»: карточка новой сцены с шестью готовыми макетами."
  ],
  "it": [
      "Tema {polka}: un chitarrista con lo sfondo rimosso davanti a una finestra di KillerVST.",
      "Tema Scuro con accento verde acqua: la webcam con lo sfondo rimosso davanti a una finestra di KillerPDF.",
      "Tema Scuro con accento verde acqua: la webcam in un cerchio con lo sfondo sfocato, e a destra la sua forma, il bordo e gli effetti.",
      "Tema Scuro con accento blu: un titolo giallo sopra una scena, con il selettore dei colori aperto.",
      "Tema 98SE: due immagini affiancate con un bordo, sotto un titolo con contorno.",
      "Tema {ectoplasm}: la scheda Nuova scena con i suoi sei layout pronti."
  ],
  "hu": [
      "{polka} téma: egy gitáros eltávolított háttérrel egy KillerVST-ablak előtt.",
      "Sötét téma türkiz kiemelőszínnel: a webkamera képe eltávolított háttérrel egy KillerPDF-ablak előtt.",
      "Sötét téma türkiz kiemelőszínnel: a webkamera egy körben, elmosott háttérrel, jobbra az alakja, a kerete és az effektusai.",
      "Sötét téma kék kiemelőszínnel: sárga címsor egy jelenet fölött, megnyitott színválasztóval.",
      "98SE téma: két keretes kép egymás mellett, fölöttük körvonalas címsor.",
      "{ectoplasm} téma: az Új jelenet kártya a hat kész elrendezéssel."
  ],
  "pl": [
      "Motyw {polka}: gitarzysta z usuniętym tłem przed oknem KillerVST.",
      "Ciemny motyw z turkusowym akcentem: obraz z kamery z usuniętym tłem przed oknem KillerPDF.",
      "Ciemny motyw z turkusowym akcentem: kamera w kole z rozmytym tłem, a po prawej jej kształt, obramowanie i efekty.",
      "Ciemny motyw z niebieskim akcentem: żółty nagłówek nad sceną i otwarty wybór koloru.",
      "Motyw 98SE: dwa obrazy z obramowaniem obok siebie, nad nimi nagłówek z konturem.",
      "Motyw {ectoplasm}: karta Nowa scena z sześcioma gotowymi układami."
  ],
  "cs": [
      "Motiv {polka}: kytarista s odstraněným pozadím před oknem KillerVST.",
      "Tmavý motiv s tyrkysovým zvýrazněním: obraz z webkamery s odstraněným pozadím před oknem KillerPDF.",
      "Tmavý motiv s tyrkysovým zvýrazněním: webkamera v kruhu s rozostřeným pozadím, vpravo její tvar, okraj a efekty.",
      "Tmavý motiv s modrým zvýrazněním: žlutý nadpis přes scénu s otevřeným výběrem barvy.",
      "Motiv 98SE: dva obrázky s okrajem vedle sebe, nad nimi nadpis s obrysem.",
      "Motiv {ectoplasm}: karta Nová scéna se šesti hotovými rozloženími."
  ],
  "es": [
      "Tema {polka}: un guitarrista sin fondo delante de una ventana de KillerVST.",
      "Tema Oscuro con acento turquesa: la cámara web sin fondo delante de una ventana de KillerPDF.",
      "Tema Oscuro con acento turquesa: la cámara web en un círculo con el fondo desenfocado, y a la derecha su forma, su borde y sus efectos.",
      "Tema Oscuro con acento azul: un título amarillo sobre una escena, con el selector de color abierto.",
      "Tema 98SE: dos imágenes con borde lado a lado, bajo un título con contorno.",
      "Tema {ectoplasm}: la tarjeta Nueva escena con sus seis diseños listos para usar."
  ],
  "de": [
      "Design {polka}: ein Gitarrist mit entferntem Hintergrund vor einem KillerVST-Fenster.",
      "Dunkles Design mit türkisem Akzent: das Webcam-Bild mit entferntem Hintergrund vor einem KillerPDF-Fenster.",
      "Dunkles Design mit türkisem Akzent: die Webcam in einem Kreis mit weichgezeichnetem Hintergrund, rechts ihre Form, ihr Rahmen und ihre Effekte.",
      "Dunkles Design mit blauem Akzent: eine gelbe Überschrift über einer Szene, dazu die geöffnete Farbauswahl.",
      "Design 98SE: zwei Bilder mit Rahmen nebeneinander, darüber eine Überschrift mit Kontur.",
      "Design {ectoplasm}: die Karte Neue Szene mit ihren sechs fertigen Layouts."
  ],
  "fr": [
      "Thème {polka} : un guitariste sans son arrière-plan devant une fenêtre de KillerVST.",
      "Thème Sombre avec accent turquoise : la webcam sans son arrière-plan devant une fenêtre de KillerPDF.",
      "Thème Sombre avec accent turquoise : la webcam dans un cercle avec l'arrière-plan flouté, et à droite sa forme, sa bordure et ses effets.",
      "Thème Sombre avec accent bleu : un titre jaune sur une scène, avec le sélecteur de couleur ouvert.",
      "Thème 98SE : deux images avec bordure côte à côte, sous un titre avec contour.",
      "Thème {ectoplasm} : la carte Nouvelle scène avec ses six dispositions prêtes à l'emploi."
  ],
  "tr": [
      "{polka} teması: arka planı kaldırılmış bir gitarist, KillerVST penceresinin önünde.",
      "Turkuaz vurgulu Koyu tema: arka planı kaldırılmış web kamerası görüntüsü, KillerPDF penceresinin önünde.",
      "Turkuaz vurgulu Koyu tema: arka planı bulanık web kamerası bir dairenin içinde, sağda şekli, kenarlığı ve efektleri.",
      "Mavi vurgulu Koyu tema: bir sahnenin üzerinde sarı bir başlık ve açık renk seçici.",
      "98SE teması: yan yana iki kenarlıklı resim, üstlerinde dış çizgili bir başlık.",
      "{ectoplasm} teması: altı hazır düzeniyle Yeni sahne kartı."
  ],
  "zh": [
      "{polka}主題：移除背景的吉他手，後方是 KillerVST 視窗。",
      "藍綠色強調色的深色主題：移除背景的網路攝影機畫面，後方是 KillerPDF 視窗。",
      "藍綠色強調色的深色主題：圓形的網路攝影機畫面與模糊的背景，右側是形狀、邊框和效果。",
      "藍色強調色的深色主題：場景上的黃色標題，並開著色彩選擇器。",
      "98SE 主題：兩張帶邊框的圖片並排，上方是有外框的標題。",
      "{ectoplasm}主題：新增場景卡片與六種現成版面。"
  ],
  "zh-cn": [
      "{polka}主题：移除背景的吉他手，后方是 KillerVST 窗口。",
      "青色强调色的深色主题：移除背景的摄像头画面，后方是 KillerPDF 窗口。",
      "青色强调色的深色主题：圆形的摄像头画面与模糊的背景，右侧是形状、边框和效果。",
      "蓝色强调色的深色主题：场景上的黄色标题，并开着颜色选择器。",
      "98SE 主题：两张带边框的图片并排，上方是带描边的标题。",
      "{ectoplasm}主题：新建场景卡片与六种现成布局。"
  ],
  "bn": [
      "{polka} থিম: পটভূমি মুছে ফেলা একজন গিটারবাদক, পেছনে KillerVST উইন্ডো।",
      "নীলাভ সবুজ অ্যাকসেন্টসহ অন্ধকার থিম: পটভূমি মুছে ফেলা ওয়েবক্যামের ছবি, পেছনে KillerPDF উইন্ডো।",
      "নীলাভ সবুজ অ্যাকসেন্টসহ অন্ধকার থিম: ঝাপসা পটভূমিসহ বৃত্তের মধ্যে ওয়েবক্যাম, আর ডানদিকে তার আকৃতি, বর্ডার ও ইফেক্ট।",
      "নীল অ্যাকসেন্টসহ অন্ধকার থিম: দৃশ্যের ওপর একটি হলুদ শিরোনাম, আর রং বাছাইয়ের উইন্ডো খোলা।",
      "98SE থিম: বর্ডারসহ দুটি ছবি পাশাপাশি, ওপরে রূপরেখা দেওয়া শিরোনাম।",
      "{ectoplasm} থিম: ছয়টি তৈরি লেআউটসহ নতুন দৃশ্য কার্ড।"
  ],
  "ja": [
      "{polka} テーマ: 背景を消したギタリストと、その後ろの KillerVST のウィンドウ。",
      "ティールのアクセントのダークテーマ: 背景を消した Web カメラの映像と、その後ろの KillerPDF のウィンドウ。",
      "ティールのアクセントのダークテーマ: 背景をぼかした円形の Web カメラと、右側の形、枠線、効果の設定。",
      "ブルーのアクセントのダークテーマ: シーンに重ねた黄色の見出しと、開いたカラーピッカー。",
      "98SE テーマ: 枠線付きの画像を 2 枚左右に並べ、上に縁取りの見出し。",
      "{ectoplasm} テーマ: 6 種類のレイアウトが並ぶ「新しいシーン」カード。"
  ],
  "kk": [
      "{polka} тақырыбы: фоны алынған гитарашы KillerVST терезесінің алдында.",
      "Көкшіл жасыл акцентті Қараңғы тақырып: фоны алынған веб-камера бейнесі KillerPDF терезесінің алдында.",
      "Көкшіл жасыл акцентті Қараңғы тақырып: фоны бұлыңғыр веб-камера шеңбер ішінде, оң жақта оның пішіні, жиегі және әсерлері.",
      "Көк акцентті Қараңғы тақырып: көрініс үстіндегі сары тақырыпша және ашық түс таңдағыш.",
      "98SE тақырыбы: жиегі бар екі сурет қатар тұр, үстінде контуры бар тақырыпша.",
      "{ectoplasm} тақырыбы: алты дайын орналасуы бар «Жаңа көрініс» картасы."
  ],
  "vi": [
      "Chủ đề {polka}: một người chơi guitar đã xóa nền, đứng trước cửa sổ KillerVST.",
      "Chủ đề Tối với màu nhấn xanh lam ngọc: hình webcam đã xóa nền, đứng trước cửa sổ KillerPDF.",
      "Chủ đề Tối với màu nhấn xanh lam ngọc: webcam trong hình tròn với nền được làm mờ, bên phải là hình dạng, viền và hiệu ứng.",
      "Chủ đề Tối với màu nhấn xanh dương: dòng tiêu đề màu vàng trên một cảnh, với bảng chọn màu đang mở.",
      "Chủ đề 98SE: hai ảnh có viền đặt cạnh nhau, bên trên là tiêu đề có viền chữ.",
      "Chủ đề {ectoplasm}: thẻ Cảnh mới với sáu bố cục có sẵn."
  ],
  "uk": [
      "Тема «{polka}»: гітарист із прибраним фоном перед вікном KillerVST.",
      "Темна тема з бірюзовим акцентом: зображення з веб-камери з прибраним фоном перед вікном KillerPDF.",
      "Темна тема з бірюзовим акцентом: веб-камера в колі з розмитим фоном, праворуч її форма, рамка й ефекти.",
      "Темна тема із синім акцентом: жовтий заголовок поверх сцени й відкрита палітра кольорів.",
      "Тема 98SE: два зображення з рамками поруч, над ними заголовок з обведенням.",
      "Тема «{ectoplasm}»: картка нової сцени із шістьма готовими макетами."
  ],
  "nb": [
      "Temaet {polka}: en gitarist med bakgrunnen fjernet foran et KillerVST-vindu.",
      "Mørkt tema med blågrønn aksent: webkamerabildet med bakgrunnen fjernet foran et KillerPDF-vindu.",
      "Mørkt tema med blågrønn aksent: webkameraet i en sirkel med uskarp bakgrunn, og formen, rammen og effektene til høyre.",
      "Mørkt tema med blå aksent: en gul overskrift over en scene, med fargevelgeren åpen.",
      "Temaet 98SE: to bilder med ramme side ved side, under en overskrift med omriss.",
      "Temaet {ectoplasm}: kortet Ny scene med de seks ferdige oppsettene."
  ],
  "pt": [
      "Tema {polka}: um guitarrista com o fundo removido na frente de uma janela do KillerVST.",
      "Tema Escuro com destaque azul-petróleo: a webcam com o fundo removido na frente de uma janela do KillerPDF.",
      "Tema Escuro com destaque azul-petróleo: a webcam em um círculo com o fundo desfocado, e à direita a forma, a borda e os efeitos.",
      "Tema Escuro com destaque azul: um título amarelo sobre uma cena, com o seletor de cores aberto.",
      "Tema 98SE: duas imagens com borda lado a lado, abaixo de um título com contorno.",
      "Tema {ectoplasm}: o cartão Nova cena com seus seis layouts prontos."
  ],
  "sl": [
      "Tema {polka}: kitarist z odstranjenim ozadjem pred oknom KillerVST.",
      "Temna tema z modrozelenim poudarkom: slika spletne kamere z odstranjenim ozadjem pred oknom KillerPDF.",
      "Temna tema z modrozelenim poudarkom: spletna kamera v krogu z zamegljenim ozadjem, na desni pa njena oblika, obroba in učinki.",
      "Temna tema z modrim poudarkom: rumen naslov čez prizor in odprt izbirnik barv.",
      "Tema 98SE: dve sliki z obrobo druga ob drugi, nad njima naslov z obrisom.",
      "Tema {ectoplasm}: kartica Nov prizor s šestimi pripravljenimi postavitvami."
  ],
  "ko": [
      "{polka} 테마: 배경을 없앤 기타 연주자와 그 뒤의 KillerVST 창.",
      "청록 강조색의 어둡게 테마: 배경을 없앤 웹캠 화면과 그 뒤의 KillerPDF 창.",
      "청록 강조색의 어둡게 테마: 배경을 흐리게 한 원형 웹캠과 오른쪽의 모양, 테두리, 효과 설정.",
      "파랑 강조색의 어둡게 테마: 장면 위의 노란색 제목과 열려 있는 색 선택기.",
      "98SE 테마: 테두리가 있는 이미지 두 장이 나란히 있고, 그 위에 윤곽선이 있는 제목.",
      "{ectoplasm} 테마: 준비된 레이아웃 여섯 가지가 있는 새 장면 카드."
  ],
  "sv": [
      "Temat {polka}: en gitarrist med bakgrunden borttagen framför ett KillerVST-fönster.",
      "Mörkt tema med blågrön accent: webbkamerabilden med bakgrunden borttagen framför ett KillerPDF-fönster.",
      "Mörkt tema med blågrön accent: webbkameran i en cirkel med oskarp bakgrund, och dess form, ram och effekter till höger.",
      "Mörkt tema med blå accent: en gul rubrik över en scen, med färgväljaren öppen.",
      "98SE-tema: två bilder med ram sida vid sida, under en rubrik med kontur.",
      "Temat {ectoplasm}: kortet Ny scen med sina sex färdiga layouter."
  ],
  "ar": [
      "سمة {polka}: عازف غيتار أُزيلت خلفيته أمام نافذة KillerVST.",
      "السمة الداكنة بلون تمييز أزرق مخضر: صورة كاميرا الويب بعد إزالة خلفيتها أمام نافذة KillerPDF.",
      "السمة الداكنة بلون تمييز أزرق مخضر: كاميرا الويب داخل دائرة بخلفية مموّهة، وعلى اليمين شكلها وحدّها وتأثيراتها.",
      "السمة الداكنة بلون تمييز أزرق: عنوان أصفر فوق مشهد، ومنتقي الألوان مفتوح.",
      "سمة 98SE: صورتان بحدود جنبًا إلى جنب، وفوقهما عنوان بحدود للحروف.",
      "سمة {ectoplasm}: بطاقة مشهد جديد بتخطيطاتها الستة الجاهزة."
  ],
  "he": [
      "ערכת הנושא {polka}: גיטריסט שהרקע שלו הוסר לפני חלון של KillerVST.",
      "ערכת נושא כהה עם הדגשה בטורקיז: תמונת מצלמת הרשת שהרקע שלה הוסר לפני חלון של KillerPDF.",
      "ערכת נושא כהה עם הדגשה בטורקיז: מצלמת הרשת בתוך עיגול עם רקע מטושטש, ומימין הצורה, המסגרת והאפקטים שלה.",
      "ערכת נושא כהה עם הדגשה בכחול: כותרת צהובה מעל סצנה, ובורר הצבעים פתוח.",
      "ערכת נושא 98SE: שתי תמונות עם מסגרת זו לצד זו, ומעליהן כותרת עם קו מתאר.",
      "ערכת הנושא {ectoplasm}: כרטיס הסצנה החדשה עם שש הפריסות המוכנות שלו."
  ],
  "fa": [
      "طرح زمینه {polka}: نوازنده گیتار با پس‌زمینه حذف‌شده جلوی پنجره KillerVST.",
      "طرح زمینه تیره با رنگ تأکید سبز‌آبی: تصویر وب‌کم با پس‌زمینه حذف‌شده جلوی پنجره KillerPDF.",
      "طرح زمینه تیره با رنگ تأکید سبز‌آبی: وب‌کم درون یک دایره با پس‌زمینه تار، و شکل، حاشیه و جلوه‌های آن در سمت راست.",
      "طرح زمینه تیره با رنگ تأکید آبی: یک عنوان زرد روی صحنه، با انتخابگر رنگ باز.",
      "طرح زمینه 98SE: دو تصویر حاشیه‌دار کنار هم، زیر یک عنوان با دورخط.",
      "طرح زمینه {ectoplasm}: کارت صحنه جدید با شش چیدمان آماده."
  ],
  "ur": [
      "{polka} تھیم: پس منظر ہٹا ہوا گٹار نواز، پیچھے KillerVST کی ونڈو۔",
      "ٹیل ایکسنٹ کے ساتھ گہرا تھیم: پس منظر ہٹی ہوئی ویب کیم کی تصویر، پیچھے KillerPDF کی ونڈو۔",
      "ٹیل ایکسنٹ کے ساتھ گہرا تھیم: دھندلے پس منظر کے ساتھ دائرے میں ویب کیم، اور دائیں طرف اس کی شکل، بارڈر اور اثرات۔",
      "نیلے ایکسنٹ کے ساتھ گہرا تھیم: منظر کے اوپر پیلی سرخی، اور رنگ منتخب کرنے کی ونڈو کھلی ہوئی۔",
      "98SE تھیم: بارڈر والی دو تصویریں ساتھ ساتھ، اور ان کے اوپر خاکے والی سرخی۔",
      "{ectoplasm} تھیم: چھ تیار ترتیبوں کے ساتھ نیا منظر کارڈ۔"
  ],
  "hi": [
      "{polka} थीम: पृष्ठभूमि हटाया हुआ गिटार वादक, पीछे KillerVST की विंडो।",
      "हरे-नीले एक्सेंट के साथ गहरी थीम: पृष्ठभूमि हटाई हुई वेबकैम की तस्वीर, पीछे KillerPDF की विंडो।",
      "हरे-नीले एक्सेंट के साथ गहरी थीम: धुंधली पृष्ठभूमि के साथ गोले में वेबकैम, और दाईं ओर उसका आकार, बॉर्डर और इफ़ेक्ट।",
      "नीले एक्सेंट के साथ गहरी थीम: दृश्य के ऊपर पीला शीर्षक, और रंग चुनने की विंडो खुली हुई।",
      "98SE थीम: बॉर्डर वाले दो चित्र अगल-बगल, और उनके ऊपर रूपरेखा वाला शीर्षक।",
      "{ectoplasm} थीम: छह तैयार लेआउट वाला नया दृश्य कार्ड।"
  ],
  "id": [
      "Tema {polka}: seorang gitaris dengan latar belakang dihapus di depan jendela KillerVST.",
      "Tema Gelap dengan aksen hijau kebiruan: gambar webcam dengan latar belakang dihapus di depan jendela KillerPDF.",
      "Tema Gelap dengan aksen hijau kebiruan: webcam dalam lingkaran dengan latar belakang buram, serta bentuk, bingkai, dan efeknya di kanan.",
      "Tema Gelap dengan aksen biru: judul kuning di atas sebuah adegan, dengan pemilih warna terbuka.",
      "Tema 98SE: dua gambar berbingkai berdampingan, di bawah judul dengan garis luar.",
      "Tema {ectoplasm}: kartu Adegan baru dengan enam tata letak siap pakai."
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    var text = I18N[locale];
    if (!text) return;
    keys.forEach(function (key, i) {
      text[key] = texts[locale][i].replace('{polka}', text.ui_theme_trashpolka).replace('{ectoplasm}', text.ui_theme_ectoplasm);
    });
  });
}());
