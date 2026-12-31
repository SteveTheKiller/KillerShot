// KillerShot 2.1.0, in every language: the guide's paragraph on the size of the sidebar's icons, its row on the edit command and
// the release notes in the shortcut list. The English text is in help.html. Load after the other kst-i18n files and before kst.js.
(function () {
  // The sidebar's icons, then the edit command.
  var text = {
    "es": ["Los iconos de la barra lateral tienen tres tamaños. Elige uno en la misma tarjeta o pulsa <b>Alt+Shift</b> con más, menos o 0. Un clic en el espacio libre encima de los iconos abre o cierra la barra lateral.",
      "Recortar los bordes lisos, girar, voltear o redimensionar una imagen, añadirle un margen, o guardarla en otro formato o como un JPEG más pequeño."],
    "fr": ["Les icônes de la barre latérale existent en trois tailles. Choisissez-en une sur la même carte ou appuyez sur <b>Alt+Shift</b> avec plus, moins ou 0. Un clic dans l'espace libre au-dessus des icônes ouvre ou ferme la barre latérale.",
      "Rogner les bords unis, pivoter, retourner ou redimensionner une image, lui ajouter une marge, ou l'enregistrer dans un autre format ou en JPEG plus léger."],
    "de": ["Die Symbole der Seitenleiste gibt es in drei Größen. Wählen Sie eine auf derselben Karte oder drücken Sie <b>Alt+Shift</b> mit Plus, Minus oder 0. Ein Klick in den freien Platz über den Symbolen öffnet oder schließt die Seitenleiste.",
      "Ein Bild von einfarbigen Rändern befreien, drehen, spiegeln, in der Größe ändern oder mit einem Rand versehen, oder es in einem anderen Format oder als kleineres JPEG speichern."],
    "it": ["Le icone della barra laterale hanno tre dimensioni. Scegline una nella stessa scheda o premi <b>Alt+Shift</b> con più, meno o 0. Un clic nello spazio libero sopra le icone apre o chiude la barra laterale.",
      "Rifila i bordi uniformi, ruota, capovolge o ridimensiona un'immagine, le aggiunge un margine, oppure la salva in un altro formato o come JPEG più piccolo."],
    "pt": ["Os ícones da barra lateral têm três tamanhos. Escolha um no mesmo cartão ou pressione <b>Alt+Shift</b> com mais, menos ou 0. Um clique no espaço livre acima dos ícones abre ou fecha a barra lateral.",
      "Aparar as bordas lisas, girar, inverter ou redimensionar uma imagem, adicionar uma margem, ou salvá-la em outro formato ou como um JPEG menor."],
    "ru": ["У значков боковой панели три размера. Выберите размер на той же карточке или нажмите <b>Alt+Shift</b> с плюсом, минусом или 0. Щелчок по свободному месту над значками открывает или закрывает боковую панель.",
      "Обрезать однотонные края, повернуть, отразить изображение, изменить его размер или добавить поля, либо сохранить его в другом формате или как JPEG меньшего размера."],
    "pl": ["Ikony na pasku bocznym mają trzy rozmiary. Wybierz jeden na tej samej karcie albo naciśnij <b>Alt+Shift</b> z plusem, minusem lub 0. Kliknięcie wolnego miejsca nad ikonami otwiera lub zamyka pasek boczny.",
      "Przytnij jednolite brzegi, obróć, odbij obraz, zmień jego rozmiar lub dodaj margines, albo zapisz go w innym formacie lub jako mniejszy plik JPEG."],
    "cs": ["Ikony postranního panelu mají tři velikosti. Vyberte jednu na téže kartě nebo stiskněte <b>Alt+Shift</b> s plus, minus nebo 0. Kliknutí do volného místa nad ikonami postranní panel otevře nebo zavře.",
      "Ořízne jednobarevné okraje, otočí, překlopí obrázek, změní jeho velikost nebo přidá okraj, případně ho uloží v jiném formátu nebo jako menší JPEG."],
    "tr": ["Kenar çubuğu simgelerinin üç boyutu vardır. Aynı karttan birini seçin ya da <b>Alt+Shift</b> ile artı, eksi veya 0 tuşuna basın. Simgelerin üstündeki boş alana tıklamak kenar çubuğunu açar veya kapatır.",
      "Bir görüntünün düz renkli kenarlarını kırpar, onu döndürür, çevirir, yeniden boyutlandırır veya kenar boşluğu ekler ya da başka bir biçimde veya daha küçük bir JPEG olarak kaydeder."],
    "uk": ["Піктограми бічної панелі мають три розміри. Виберіть розмір на тій самій картці або натисніть <b>Alt+Shift</b> із плюсом, мінусом чи 0. Клацання вільного місця над піктограмами відкриває або закриває бічну панель.",
      "Обрізати однотонні краї, повернути, віддзеркалити зображення, змінити його розмір або додати поля, чи зберегти його в іншому форматі або як менший JPEG."],
    "sv": ["Ikonerna i sidofältet finns i tre storlekar. Välj en på samma kort eller tryck på <b>Alt+Shift</b> med plus, minus eller 0. Ett klick på den fria ytan ovanför ikonerna öppnar eller stänger sidofältet.",
      "Beskär enfärgade kanter, rotera, vänd eller ändra storlek på en bild, lägg till en marginal, eller spara den i ett annat format eller som en mindre JPEG."],
    "nb": ["Ikonene i sidepanelet finnes i tre størrelser. Velg en på samme kort, eller trykk på <b>Alt+Shift</b> med pluss, minus eller 0. Et klikk på den ledige plassen over ikonene åpner eller lukker sidepanelet.",
      "Beskjær ensfargede kanter, roter, vend eller endre størrelsen på et bilde, legg til en marg, eller lagre det i et annet format eller som en mindre JPEG."],
    "hu": ["Az oldalsáv ikonjai három méretben jelenhetnek meg. Válasszon egyet ugyanazon a kártyán, vagy nyomja meg az <b>Alt+Shift</b> billentyűket a plusz, a mínusz vagy a 0 billentyűvel. Az ikonok feletti szabad helyre kattintva az oldalsáv kinyílik vagy bezárul.",
      "Levágja egy kép egyszínű széleit, elforgatja, tükrözi, átméretezi vagy margót ad hozzá, illetve más formátumban vagy kisebb JPEG-ként menti."],
    "ja": ["サイドバーのアイコンには 3 つのサイズがあります。同じカードで選ぶか、<b>Alt+Shift</b> とプラス、マイナス、0 のいずれかを押します。アイコンの上の空いている場所をクリックすると、サイドバーが開閉します。",
      "画像の無地の縁の切り取り、回転、反転、サイズ変更、余白の追加を行うか、別の形式やより小さい JPEG で保存します。"],
    "ko": ["사이드바 아이콘은 세 가지 크기가 있습니다. 같은 카드에서 고르거나 <b>Alt+Shift</b>와 함께 더하기, 빼기 또는 0을 누르세요. 아이콘 위의 빈 공간을 클릭하면 사이드바가 열리거나 닫힙니다.",
      "이미지의 단색 가장자리를 잘라내고, 회전하고, 뒤집고, 크기를 바꾸거나 여백을 추가합니다. 다른 형식이나 더 작은 JPEG로 저장할 수도 있습니다."],
    "vi": ["Biểu tượng trên thanh bên có ba kích thước. Hãy chọn một kích thước trên cùng thẻ đó hoặc nhấn <b>Alt+Shift</b> với phím cộng, trừ hoặc 0. Nhấp vào khoảng trống phía trên các biểu tượng để mở hoặc đóng thanh bên.",
      "Cắt viền trơn, xoay, lật, đổi kích thước ảnh hoặc thêm lề, hoặc lưu ảnh ở định dạng khác hay thành tệp JPEG nhỏ hơn."],
    "id": ["Ikon bilah samping memiliki tiga ukuran. Pilih salah satunya di kartu yang sama atau tekan <b>Alt+Shift</b> dengan plus, minus, atau 0. Klik di ruang kosong di atas ikon membuka atau menutup bilah samping.",
      "Pangkas tepi polos, putar, balik, atau ubah ukuran gambar, tambahkan margin, atau simpan dalam format lain atau sebagai JPEG yang lebih kecil."],
    "bn": ["সাইডবারের আইকনের তিনটি আকার আছে। একই কার্ড থেকে একটি বেছে নিন, অথবা <b>Alt+Shift</b>-এর সঙ্গে প্লাস, মাইনাস বা 0 চাপুন। আইকনগুলোর উপরের ফাঁকা জায়গায় ক্লিক করলে সাইডবার খোলে বা বন্ধ হয়।",
      "ছবির একরঙা কিনারা ছাঁটুন, ছবি ঘোরান, উল্টান, আকার বদলান বা মার্জিন যোগ করুন, অথবা অন্য ফরম্যাটে বা আরও ছোট JPEG হিসেবে সংরক্ষণ করুন।"],
    "kk": ["Бүйірлік тақта белгішелерінің үш өлшемі бар. Сол карточкадан біреуін таңдаңыз немесе <b>Alt+Shift</b> пернелерін плюс, минус не 0 пернесімен бірге басыңыз. Белгішелердің үстіндегі бос орынды бассаңыз, бүйірлік тақта ашылады немесе жабылады.",
      "Суреттің біртүсті шеттерін қиып тастау, суретті бұру, аудару, өлшемін өзгерту немесе жиек қосу, не болмаса оны басқа пішімде немесе кішірек JPEG ретінде сақтау."],
    "sl": ["Ikone v stranski vrstici so na voljo v treh velikostih. Izberite eno na isti kartici ali pritisnite <b>Alt+Shift</b> s plusom, minusom ali 0. Klik na prosto mesto nad ikonami odpre ali zapre stransko vrstico.",
      "Obreži enobarvne robove, zavrti, zrcali sliko, spremeni njeno velikost ali dodaj rob, ali pa jo shrani v drugi obliki ali kot manjši JPEG."],
    "hi": ["साइडबार के आइकन तीन आकारों में आते हैं। उसी कार्ड पर कोई एक चुनें या <b>Alt+Shift</b> के साथ प्लस, माइनस या 0 दबाएँ। आइकनों के ऊपर की खाली जगह पर क्लिक करने से साइडबार खुलता या बंद होता है।",
      "तस्वीर के एक रंग वाले किनारे काटें, उसे घुमाएँ, पलटें, उसका आकार बदलें या हाशिया जोड़ें, या उसे किसी दूसरे फ़ॉर्मैट में या छोटे JPEG के रूप में सहेजें।"],
    "zh-cn": ["侧边栏图标有三种大小。可在同一张卡片上选择，或按 <b>Alt+Shift</b> 加加号、减号或 0。点击图标上方的空白处可打开或关闭侧边栏。",
      "裁掉图片的纯色边缘，旋转、翻转、调整大小或添加边距，或者将其另存为其他格式或更小的 JPEG。"],
    "zh": ["側邊欄圖示有三種大小。可在同一張卡片上選擇，或按 <b>Alt+Shift</b> 加上加號、減號或 0。按一下圖示上方的空白處可開啟或關閉側邊欄。",
      "裁掉圖片的純色邊緣，旋轉、翻轉、調整大小或加上邊距，或者將其儲存為其他格式或較小的 JPEG。"],
    "ar": ["لأيقونات الشريط الجانبي ثلاثة أحجام. اختر أحدها على البطاقة نفسها، أو اضغط <b>Alt+Shift</b> مع زائد أو ناقص أو 0. النقر على المساحة الخالية فوق الأيقونات يفتح الشريط الجانبي أو يغلقه.",
      "قص الحواف ذات اللون الواحد من صورة أو تدويرها أو قلبها أو تغيير حجمها أو إضافة هامش إليها، أو حفظها بتنسيق آخر أو كملف JPEG أصغر."],
    "he": ["לסמלים בסרגל הצד יש שלושה גדלים. בחרו אחד באותו כרטיס או הקישו <b>Alt+Shift</b> עם פלוס, מינוס או 0. לחיצה על השטח הפנוי שמעל הסמלים פותחת או סוגרת את סרגל הצד.",
      "חותך שוליים חלקים מתמונה, מסובב, הופך או משנה את גודלה, מוסיף לה שוליים, או שומר אותה בתבנית אחרת או כקובץ JPEG קטן יותר."],
    "fa": ["نمادهای نوار کناری سه اندازه دارند. یکی را در همان کارت انتخاب کنید یا <b>Alt+Shift</b> را همراه با به‌علاوه، منها یا 0 فشار دهید. کلیک روی فضای خالی بالای نمادها نوار کناری را باز یا بسته می‌کند.",
      "لبه‌های یکدست تصویر را می‌برد، آن را می‌چرخاند، برمی‌گرداند، تغییر اندازه می‌دهد یا حاشیه اضافه می‌کند، یا آن را در قالبی دیگر یا به‌صورت JPEG کوچک‌تر ذخیره می‌کند."],
    "ur": ["سائیڈ بار کے آئیکنز کے تین سائز ہیں۔ اسی کارڈ پر ایک چنیں یا <b>Alt+Shift</b> کے ساتھ پلس، مائنس یا 0 دبائیں۔ آئیکنز کے اوپر خالی جگہ پر کلک کرنے سے سائیڈ بار کھلتی یا بند ہوتی ہے۔",
      "تصویر کے یک رنگ کنارے کاٹیں، اسے گھمائیں، پلٹیں، اس کا سائز بدلیں یا حاشیہ شامل کریں، یا اسے کسی اور فارمیٹ میں یا چھوٹی JPEG کے طور پر محفوظ کریں۔"],
    "nl": ["De pictogrammen in de zijbalk zijn er in drie groottes. Kies er een op dezelfde kaart of druk op <b>Alt+Shift</b> met plus, min of 0. Een klik in de vrije ruimte boven de pictogrammen opent of sluit de zijbalk.",
      "Effen randen van een afbeelding afsnijden, de afbeelding draaien, spiegelen, het formaat wijzigen of een marge toevoegen, of opslaan in een andere indeling of als kleinere JPEG."],
    "th": ["ไอคอนในแถบด้านข้างมีสามขนาด เลือกได้บนการ์ดเดียวกัน หรือกด <b>Alt+Shift</b> พร้อมปุ่มบวก ลบ หรือ 0 คลิกที่ว่างเหนือไอคอนเพื่อเปิดหรือปิดแถบด้านข้าง",
      "ตัดขอบสีเรียบ หมุน พลิก ปรับขนาดรูปภาพ หรือเพิ่มระยะขอบ หรือบันทึกเป็นรูปแบบอื่นหรือเป็น JPEG ที่เล็กลง"]
  };
  // The shortcut list's row for Shift+F12, in the app's own words (Str_KS_ReleaseNotes).
  var releaseNotes = {
    "es": "Notas de la versión", "fr": "Notes de version", "de": "Versionshinweise", "it": "Note di rilascio", "pt": "Notas da versão",
    "ru": "Примечания к выпуску", "pl": "Informacje o wydaniu", "cs": "Poznámky k vydání", "tr": "Sürüm notları", "uk": "Примітки до випуску",
    "sv": "Versionsinformation", "nb": "Versjonsmerknader", "hu": "Kiadási megjegyzések", "ja": "リリースノート", "ko": "릴리스 정보",
    "vi": "Ghi chú phát hành", "id": "Catatan rilis", "bn": "রিলিজ নোট", "kk": "Шығарылым ескертпелері", "sl": "Opombe ob izdaji",
    "hi": "रिलीज़ नोट", "zh-cn": "发行说明", "zh": "版本資訊", "ar": "ملاحظات الإصدار", "he": "הערות מהדורה", "fa": "یادداشت‌های انتشار",
    "ur": "ریلیز نوٹس", "nl": "Releaseopmerkingen", "th": "บันทึกประจำรุ่น"
  };
  Object.keys(text).forEach(function (locale) {
    if (!I18N[locale]) return;
    I18N[locale].hs_releasenotes = releaseNotes[locale];
    I18N[locale].h_strip_size = text[locale][0];
    I18N[locale].hc_edit = text[locale][1];
  });
}());
