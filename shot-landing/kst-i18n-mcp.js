// KillerMCP 2.0 on the MCP page, in every language. The English text is in mcp.html.
// Load after the other kst-i18n files and before kst.js.
(function () {
  var keys = ["mcp_linux", "mcp_tools_intro", "mcp_tool_16_title", "mcp_tool_16_body", "mcp_tool_17_title", "mcp_tool_17_body"];
  var texts = {
  "es": [
      "KillerMCP también funciona en Linux de 64 bits, donde sus herramientas de KillerShot necesitan KillerShot 2.0.1 o posterior. <a href=\"https://killertools.net/mcp\">Descargas e instalación para Linux</a>",
      "KillerMCP ofrece veinticinco herramientas de KillerShot.",
      "Gestionar capturas",
      "Exporta, copia o abre una captura de la biblioteca, la mueve a una colección o le añade una nota. Eliminar una captura es permanente y hay que confirmarlo.",
      "Organizar colecciones",
      "Lista, crea y renombra colecciones, o elimina una y conserva sus capturas."
  ],
  "fr": [
      "KillerMCP fonctionne aussi sous Linux 64 bits, où ses outils KillerShot nécessitent KillerShot 2.0.1 ou une version ultérieure. <a href=\"https://killertools.net/mcp\">Téléchargements et installation pour Linux</a>",
      "KillerMCP met à disposition vingt-cinq outils KillerShot.",
      "Gérer les captures",
      "Exporte, copie ou ouvre une capture de la bibliothèque, la déplace dans une collection ou y ajoute une note. La suppression d'une capture est définitive et doit être confirmée.",
      "Organiser les collections",
      "Liste, crée et renomme des collections, ou en supprime une en conservant ses captures."
  ],
  "de": [
      "KillerMCP läuft auch unter 64-Bit-Linux. Dort brauchen die KillerShot-Tools KillerShot 2.0.1 oder neuer. <a href=\"https://killertools.net/mcp\">Linux-Downloads und Einrichtung</a>",
      "KillerMCP stellt fünfundzwanzig KillerShot-Tools bereit.",
      "Aufnahmen verwalten",
      "Exportiert, kopiert oder öffnet eine Aufnahme aus der Bibliothek, verschiebt sie in eine Sammlung oder fügt ihr eine Notiz hinzu. Das Löschen einer Aufnahme ist endgültig und muss bestätigt werden.",
      "Sammlungen organisieren",
      "Listet Sammlungen auf, erstellt und benennt sie um oder löscht eine und behält ihre Aufnahmen."
  ],
  "it": [
      "KillerMCP funziona anche su Linux a 64 bit, dove i suoi strumenti di KillerShot richiedono KillerShot 2.0.1 o successivo. <a href=\"https://killertools.net/mcp\">Download e configurazione per Linux</a>",
      "KillerMCP mette a disposizione venticinque strumenti di KillerShot.",
      "Gestisci le catture",
      "Esporta, copia o apre una cattura della libreria, la sposta in una raccolta o le aggiunge una nota. L'eliminazione di una cattura è definitiva e va confermata.",
      "Organizza le raccolte",
      "Elenca, crea e rinomina le raccolte, oppure ne elimina una mantenendone le catture."
  ],
  "pt": [
      "O KillerMCP também funciona no Linux de 64 bits, onde as ferramentas do KillerShot precisam do KillerShot 2.0.1 ou mais recente. <a href=\"https://killertools.net/mcp\">Downloads e configuração para Linux</a>",
      "O KillerMCP oferece vinte e cinco ferramentas do KillerShot.",
      "Gerenciar capturas",
      "Exporta, copia ou abre uma captura da biblioteca, move a captura para uma coleção ou adiciona uma nota a ela. Excluir uma captura é permanente e precisa ser confirmado.",
      "Organizar coleções",
      "Lista, cria e renomeia coleções, ou exclui uma e mantém as capturas dela."
  ],
  "ru": [
      "KillerMCP работает и в 64-разрядном Linux, где его инструментам KillerShot нужен KillerShot 2.0.1 или новее. <a href=\"https://killertools.net/mcp\">Загрузки и настройка для Linux</a>",
      "KillerMCP предоставляет двадцать пять инструментов KillerShot.",
      "Управление снимками",
      "Экспортирует, копирует или открывает снимок из библиотеки, переносит его в коллекцию или добавляет к нему заметку. Удаление снимка необратимо и требует подтверждения.",
      "Упорядочивание коллекций",
      "Выводит список коллекций, создаёт и переименовывает их или удаляет одну коллекцию, сохраняя её снимки."
  ],
  "pl": [
      "KillerMCP działa też w 64-bitowym systemie Linux, gdzie jego narzędzia KillerShot wymagają KillerShot 2.0.1 lub nowszego. <a href=\"https://killertools.net/mcp\">Pobieranie i konfiguracja dla systemu Linux</a>",
      "KillerMCP udostępnia dwadzieścia pięć narzędzi KillerShot.",
      "Zarządzanie zrzutami",
      "Eksportuje, kopiuje lub otwiera zrzut z biblioteki, przenosi go do kolekcji albo dodaje do niego notatkę. Usunięcie zrzutu jest trwałe i wymaga potwierdzenia.",
      "Porządkowanie kolekcji",
      "Wyświetla listę kolekcji, tworzy je i zmienia ich nazwy albo usuwa jedną z nich, zachowując jej zrzuty."
  ],
  "cs": [
      "KillerMCP běží také na 64bitovém Linuxu, kde jeho nástroje KillerShot vyžadují KillerShot 2.0.1 nebo novější. <a href=\"https://killertools.net/mcp\">Stažení a nastavení pro Linux</a>",
      "KillerMCP zpřístupňuje pětadvacet nástrojů KillerShot.",
      "Správa snímků",
      "Exportuje, zkopíruje nebo otevře snímek z knihovny, přesune ho do kolekce nebo k němu přidá poznámku. Smazání snímku je trvalé a musí se potvrdit.",
      "Uspořádání kolekcí",
      "Vypíše, vytvoří a přejmenuje kolekce nebo jednu smaže a ponechá její snímky."
  ],
  "tr": [
      "KillerMCP 64 bit Linux'ta da çalışır; KillerShot araçları orada KillerShot 2.0.1 veya daha yenisini gerektirir. <a href=\"https://killertools.net/mcp\">Linux indirmeleri ve kurulum</a>",
      "KillerMCP yirmi beş KillerShot aracı sunar.",
      "Görüntüleri yönet",
      "Kitaplıktaki bir görüntüyü dışa aktarır, kopyalar veya açar, bir koleksiyona taşır ya da ona not ekler. Bir görüntüyü silmek kalıcıdır ve onaylanması gerekir.",
      "Koleksiyonları düzenle",
      "Koleksiyonları listeler, oluşturur ve yeniden adlandırır ya da birini silip görüntülerini korur."
  ],
  "uk": [
      "KillerMCP працює і в 64-бітному Linux, де його інструментам KillerShot потрібен KillerShot 2.0.1 або новіший. <a href=\"https://killertools.net/mcp\">Завантаження та налаштування для Linux</a>",
      "KillerMCP надає двадцять п'ять інструментів KillerShot.",
      "Керування знімками",
      "Експортує, копіює або відкриває знімок із бібліотеки, переміщує його до колекції або додає до нього нотатку. Видалення знімка незворотне й потребує підтвердження.",
      "Упорядкування колекцій",
      "Показує список колекцій, створює й перейменовує їх або видаляє одну, зберігаючи її знімки."
  ],
  "sv": [
      "KillerMCP fungerar också på 64-bitars Linux, där KillerShot-verktygen kräver KillerShot 2.0.1 eller senare. <a href=\"https://killertools.net/mcp\">Linux-nedladdningar och installation</a>",
      "KillerMCP erbjuder tjugofem KillerShot-verktyg.",
      "Hantera skärmbilder",
      "Exportera, kopiera eller öppna en skärmbild från biblioteket, flytta den till en samling eller lägg till en anteckning på den. Att ta bort en skärmbild är permanent och måste bekräftas.",
      "Organisera samlingar",
      "Lista, skapa och byt namn på samlingar, eller ta bort en och behåll dess skärmbilder."
  ],
  "nb": [
      "KillerMCP kjører også på 64-bit Linux, der KillerShot-verktøyene krever KillerShot 2.0.1 eller nyere. <a href=\"https://killertools.net/mcp\">Linux-nedlastinger og oppsett</a>",
      "KillerMCP gir tilgang til tjuefem KillerShot-verktøy.",
      "Administrer skjermbilder",
      "Eksporterer, kopierer eller åpner et skjermbilde fra biblioteket, flytter det til en samling eller legger til et notat på det. Sletting av et skjermbilde er permanent og må bekreftes.",
      "Organiser samlinger",
      "Lister opp, oppretter og endrer navn på samlinger, eller sletter én og beholder skjermbildene."
  ],
  "hu": [
      "A KillerMCP 64 bites Linuxon is fut, ahol a KillerShot-eszközeihez KillerShot 2.0.1 vagy újabb kell. <a href=\"https://killertools.net/mcp\">Linux-letöltések és beállítás</a>",
      "A KillerMCP huszonöt KillerShot-eszközt kínál.",
      "Képek kezelése",
      "Exportál, másol vagy megnyit egy képet a könyvtárból, áthelyezi egy gyűjteménybe, vagy jegyzetet fűz hozzá. A kép törlése végleges, és meg kell erősíteni.",
      "Gyűjtemények rendezése",
      "Listázza és létrehozza a gyűjteményeket, átnevezi őket, vagy töröl egyet, és megtartja a képeit."
  ],
  "ja": [
      "KillerMCP は 64 ビット Linux でも動作します。Linux で KillerShot のツールを使うには、KillerShot 2.0.1 以降が必要です。<a href=\"https://killertools.net/mcp\">Linux のダウンロードとセットアップ</a>",
      "KillerMCP は 25 個の KillerShot ツールを提供します。",
      "画像を管理",
      "ライブラリの画像をエクスポート、コピー、または開き、コレクションに移動したり、メモを追加したりします。削除は元に戻せず、確認が必要です。",
      "コレクションを整理",
      "コレクションの一覧表示、作成、名前の変更を行います。コレクションを削除しても、画像は残ります。"
  ],
  "ko": [
      "KillerMCP는 64비트 Linux에서도 실행되며, 여기서 KillerShot 도구를 쓰려면 KillerShot 2.0.1 이상이 필요합니다. <a href=\"https://killertools.net/mcp\">Linux 다운로드 및 설정</a>",
      "KillerMCP는 KillerShot 도구 스물다섯 개를 제공합니다.",
      "캡처 관리",
      "라이브러리의 캡처를 내보내거나 복사하거나 열고, 컬렉션으로 옮기거나 메모를 추가합니다. 캡처 삭제는 영구적이며 확인이 필요합니다.",
      "컬렉션 정리",
      "컬렉션을 나열, 생성, 이름 변경하거나, 컬렉션 하나를 삭제하고 그 캡처는 유지합니다."
  ],
  "vi": [
      "KillerMCP cũng chạy trên Linux 64 bit, nơi các công cụ KillerShot cần KillerShot 2.0.1 trở lên. <a href=\"https://killertools.net/mcp\">Tải xuống và cài đặt cho Linux</a>",
      "KillerMCP cung cấp hai mươi lăm công cụ của KillerShot.",
      "Quản lý ảnh",
      "Xuất, sao chép hoặc mở một ảnh trong thư viện, chuyển ảnh vào một bộ sưu tập hoặc thêm ghi chú cho ảnh. Xóa ảnh là vĩnh viễn và cần được xác nhận.",
      "Sắp xếp bộ sưu tập",
      "Liệt kê, tạo và đổi tên bộ sưu tập, hoặc xóa một bộ sưu tập và giữ lại các ảnh của nó."
  ],
  "id": [
      "KillerMCP juga berjalan di Linux 64-bit, dan di sana alat KillerShot-nya memerlukan KillerShot 2.0.1 atau yang lebih baru. <a href=\"https://killertools.net/mcp\">Unduhan dan penyiapan Linux</a>",
      "KillerMCP menyediakan dua puluh lima alat KillerShot.",
      "Kelola tangkapan",
      "Ekspor, salin, atau buka tangkapan dari pustaka, pindahkan ke koleksi, atau tambahkan catatan padanya. Menghapus tangkapan bersifat permanen dan harus dikonfirmasi.",
      "Atur koleksi",
      "Daftarkan, buat, dan ubah nama koleksi, atau hapus satu koleksi dan pertahankan tangkapannya."
  ],
  "bn": [
      "KillerMCP 64-বিট Linux-এও চলে, আর সেখানে এর KillerShot টুলের জন্য KillerShot 2.0.1 বা তার নতুন সংস্করণ দরকার। <a href=\"https://killertools.net/mcp\">Linux ডাউনলোড ও সেটআপ</a>",
      "KillerMCP পঁচিশটি KillerShot টুল দেয়।",
      "ছবি পরিচালনা",
      "লাইব্রেরি থেকে একটি ছবি এক্সপোর্ট করে, কপি করে বা খোলে, কালেকশনে সরায় বা তাতে নোট যোগ করে। ছবি মুছে ফেলা স্থায়ী এবং তা নিশ্চিত করতে হয়।",
      "কালেকশন সাজানো",
      "কালেকশনের তালিকা দেয়, তৈরি করে ও নাম বদলায়, অথবা একটি কালেকশন মুছে তার ছবিগুলো রেখে দেয়।"
  ],
  "kk": [
      "KillerMCP 64 биттік Linux жүйесінде де жұмыс істейді, онда оның KillerShot құралдарына KillerShot 2.0.1 немесе одан жаңа нұсқа қажет. <a href=\"https://killertools.net/mcp\">Linux үшін жүктеп алу және орнату</a>",
      "KillerMCP жиырма бес KillerShot құралын ұсынады.",
      "Түсірілімдерді басқару",
      "Кітапханадағы түсірілімді экспорттайды, көшіреді немесе ашады, жинаққа жылжытады немесе оған жазба қосады. Түсірілімді жою қайтарылмайды және растауды қажет етеді.",
      "Жинақтарды реттеу",
      "Жинақтарды тізімдейді, жасайды және атын өзгертеді немесе біреуін жояды да, түсірілімдерін сақтайды."
  ],
  "sl": [
      "KillerMCP deluje tudi v 64-bitnem sistemu Linux, kjer njegova orodja KillerShot zahtevajo KillerShot 2.0.1 ali novejši. <a href=\"https://killertools.net/mcp\">Prenosi in namestitev za Linux</a>",
      "KillerMCP ponuja petindvajset orodij KillerShot.",
      "Upravljaj posnetke",
      "Izvozi, kopiraj ali odpri posnetek iz knjižnice, ga premakni v zbirko ali mu dodaj zapisek. Brisanje posnetka je trajno in ga je treba potrditi.",
      "Uredi zbirke",
      "Naštej, ustvari in preimenuj zbirke ali izbriši eno zbirko in obdrži njene posnetke."
  ],
  "hi": [
      "KillerMCP 64-बिट Linux पर भी चलता है, जहाँ इसके KillerShot टूल को KillerShot 2.0.1 या उससे नया संस्करण चाहिए। <a href=\"https://killertools.net/mcp\">Linux डाउनलोड और सेटअप</a>",
      "KillerMCP पच्चीस KillerShot टूल उपलब्ध कराता है।",
      "कैप्चर प्रबंधित करें",
      "लाइब्रेरी के किसी कैप्चर को निर्यात करें, कॉपी करें या खोलें, उसे किसी संग्रह में ले जाएँ, या उसमें नोट जोड़ें। कैप्चर हटाना स्थायी है और उसकी पुष्टि करनी पड़ती है।",
      "संग्रह व्यवस्थित करें",
      "संग्रहों की सूची देखें, उन्हें बनाएँ और उनका नाम बदलें, या किसी एक संग्रह को हटाएँ और उसके कैप्चर रखें।"
  ],
  "zh-cn": [
      "KillerMCP 也能在 64 位 Linux 上运行，在那里它的 KillerShot 工具需要 KillerShot 2.0.1 或更高版本。<a href=\"https://killertools.net/mcp\">Linux 下载与设置</a>",
      "KillerMCP 提供二十五个 KillerShot 工具。",
      "管理截图",
      "导出、复制或打开库中的截图，将其移到某个集合，或为其添加备注。删除截图是永久性的，并且必须确认。",
      "整理集合",
      "列出、创建和重命名集合，或删除某个集合并保留其中的截图。"
  ],
  "zh": [
      "KillerMCP 也能在 64 位元 Linux 上執行，在那裡它的 KillerShot 工具需要 KillerShot 2.0.1 或更新版本。<a href=\"https://killertools.net/mcp\">Linux 下載與設定</a>",
      "KillerMCP 提供二十五個 KillerShot 工具。",
      "管理截圖",
      "匯出、複製或開啟圖庫中的截圖，將其移到某個集合，或為其加上備註。刪除截圖是永久性的，而且必須確認。",
      "整理集合",
      "列出、建立和重新命名集合，或刪除某個集合並保留其中的截圖。"
  ],
  "ar": [
      "يعمل KillerMCP أيضًا على Linux 64 بت، وهناك تحتاج أدوات KillerShot فيه إلى KillerShot 2.0.1 أو أحدث. <a href=\"https://killertools.net/mcp\">تنزيلات Linux وإعداده</a>",
      "يوفّر KillerMCP خمسًا وعشرين أداة من KillerShot.",
      "إدارة اللقطات",
      "تصدير لقطة من المكتبة أو نسخها أو فتحها، أو نقلها إلى مجموعة، أو إضافة ملاحظة إليها. حذف لقطة دائم ويجب تأكيده.",
      "تنظيم المجموعات",
      "سرد المجموعات وإنشاؤها وإعادة تسميتها، أو حذف إحداها مع الإبقاء على لقطاتها."
  ],
  "he": [
      "KillerMCP פועל גם ב-Linux של 64 סיביות, ושם כלי KillerShot שלו זקוקים ל-KillerShot 2.0.1 ומעלה. <a href=\"https://killertools.net/mcp\">הורדות והגדרה ל-Linux</a>",
      "KillerMCP חושף עשרים וחמישה כלי KillerShot.",
      "ניהול צילומים",
      "מייצא, מעתיק או פותח צילום מהספרייה, מעביר אותו לאוסף או מוסיף לו הערה. מחיקת צילום היא קבועה וצריך לאשר אותה.",
      "ארגון אוספים",
      "מציג רשימה של אוספים, יוצר אותם ומשנה את שמם, או מוחק אוסף אחד ושומר על הצילומים שלו."
  ],
  "fa": [
      "KillerMCP روی Linux 64 بیتی هم اجرا می‌شود و در آنجا ابزارهای KillerShot آن به KillerShot 2.0.1 یا جدیدتر نیاز دارند. <a href=\"https://killertools.net/mcp\">دانلودها و راه‌اندازی Linux</a>",
      "KillerMCP بیست و پنج ابزار KillerShot را در اختیار می‌گذارد.",
      "مدیریت عکس‌ها",
      "یک عکس را از کتابخانه برون‌بری، کپی یا باز می‌کند، به یک مجموعه منتقل می‌کند یا برایش یادداشت اضافه می‌کند. حذف یک عکس دائمی است و باید تأیید شود.",
      "سازمان‌دهی مجموعه‌ها",
      "مجموعه‌ها را فهرست می‌کند، می‌سازد و تغییر نام می‌دهد، یا یکی را حذف می‌کند و عکس‌هایش را نگه می‌دارد."
  ],
  "ur": [
      "KillerMCP 64 بٹ Linux پر بھی چلتا ہے، جہاں اس کے KillerShot ٹولز کو KillerShot 2.0.1 یا اس سے نیا ورژن درکار ہے۔ <a href=\"https://killertools.net/mcp\">Linux ڈاؤن لوڈز اور سیٹ اپ</a>",
      "KillerMCP پچیس KillerShot ٹولز پیش کرتا ہے۔",
      "کیپچرز کا نظم کریں",
      "لائبریری کے کسی کیپچر کو برآمد کریں، کاپی کریں یا کھولیں، اسے کسی مجموعے میں منتقل کریں، یا اس میں نوٹ شامل کریں۔ کیپچر حذف کرنا مستقل ہے اور اس کی تصدیق کرنی پڑتی ہے۔",
      "مجموعے ترتیب دیں",
      "مجموعوں کی فہرست دیں، انہیں بنائیں اور ان کا نام بدلیں، یا کوئی ایک مجموعہ حذف کریں اور اس کے کیپچرز رکھیں۔"
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });

  // The cards on the page's tools tab that cover several tools, and their prompts.
  var cardKeys = ["mcp_card_cap_t", "mcp_card_cap_b", "mcp_card_list_t", "mcp_card_list_b", "mcp_card_lib_b", "mcp_card_col_x", "mcp_card_text_t", "mcp_card_text_x", "mcp_card_edit_x", "mcp_card_set_x"];
  var cards = {
  "es": ["Capturar la pantalla", "Captura un monitor, todos los monitores, un rectángulo o una sola ventana, aunque esté tapada.", "Listar monitores y ventanas", "Muestra el número y el tamaño de cada monitor, y las ventanas que se pueden capturar.", "Encuentra sus capturas más recientes o busca en la biblioteca cifrada de KillerShot.", "killershot muestra mis colecciones", "Leer texto y códigos QR", "killer lee el texto de receipt.png", "killer añade un borde a photo.png", "killershot muestra mi configuración"],
  "fr": ["Capturer l'écran", "Capture un écran, tous les écrans, un rectangle ou une seule fenêtre, même masquée par une autre.", "Lister les écrans et les fenêtres", "Affiche le numéro et la taille de chaque écran, ainsi que les fenêtres capturables.", "Retrouve vos captures les plus récentes ou cherche dans la bibliothèque chiffrée de KillerShot.", "killershot liste mes collections", "Lire le texte et les codes QR", "killer lis le texte de receipt.png", "killer ajoute une bordure à photo.png", "killershot affiche mes réglages"],
  "de": ["Bildschirm aufnehmen", "Nimmt einen Monitor, alle Monitore, ein Rechteck oder ein einzelnes Fenster auf, auch wenn es verdeckt ist.", "Monitore und Fenster auflisten", "Zeigt Nummer und Größe jedes Monitors sowie die Fenster, die sich aufnehmen lassen.", "Findet Ihre neuesten Aufnahmen oder durchsucht die verschlüsselte Bibliothek von KillerShot.", "killershot liste meine Sammlungen auf", "Text und QR-Codes lesen", "killer lies den Text in receipt.png", "killer füge photo.png einen Rahmen hinzu", "killershot zeig meine Einstellungen"],
  "it": ["Cattura lo schermo", "Cattura un monitor, tutti i monitor, un rettangolo o una singola finestra, anche se è coperta.", "Elenca monitor e finestre", "Mostra il numero e le dimensioni di ogni monitor e le finestre che si possono catturare.", "Trova le tue catture più recenti o cerca nella libreria cifrata di KillerShot.", "killershot elenca le mie raccolte", "Leggi testo e codici QR", "killer leggi il testo in receipt.png", "killer aggiungi un bordo a photo.png", "killershot mostra le mie impostazioni"],
  "pt": ["Capturar a tela", "Captura um monitor, todos os monitores, um retângulo ou uma única janela, mesmo que esteja coberta.", "Listar monitores e janelas", "Mostra o número e o tamanho de cada monitor e as janelas que podem ser capturadas.", "Encontra suas capturas mais recentes ou pesquisa na biblioteca criptografada do KillerShot.", "killershot liste minhas coleções", "Ler texto e códigos QR", "killer leia o texto em receipt.png", "killer adicione uma borda a photo.png", "killershot mostre minhas configurações"],
  "nb": ["Ta bilde av skjermen", "Tar skjermbilde av én skjerm, alle skjermer, et rektangel eller ett vindu, også når vinduet er dekket til.", "List skjermer og vinduer", "Viser nummeret og størrelsen til hver skjerm, og vinduene det kan tas bilde av.", "Finner de nyeste skjermbildene dine eller søker i KillerShots krypterte bibliotek.", "killershot list samlingene mine", "Les tekst og QR-koder", "killer les teksten i receipt.png", "killer legg til en ramme på photo.png", "killershot vis innstillingene mine"],
  "sv": ["Ta en skärmbild", "Ta en skärmbild av en skärm, alla skärmar, en rektangel eller ett enda fönster, även när det är övertäckt.", "Lista skärmar och fönster", "Visa varje skärms nummer och storlek, och de fönster som går att ta bilder av.", "Hitta dina nyaste skärmbilder eller sök i KillerShots krypterade bibliotek.", "killershot lista mina samlingar", "Läs text och QR-koder", "killer läs texten i receipt.png", "killer lägg till en ram på photo.png", "killershot visa mina inställningar"],
  "pl": ["Zrzut ekranu", "Robi zrzut jednego monitora, wszystkich monitorów, prostokąta lub pojedynczego okna, nawet zasłoniętego.", "Lista monitorów i okien", "Pokazuje numer i rozmiar każdego monitora oraz okna, które można przechwycić.", "Znajduje najnowsze zrzuty lub przeszukuje zaszyfrowaną bibliotekę KillerShot.", "killershot pokaż listę moich kolekcji", "Odczytaj tekst i kody QR", "killer odczytaj tekst z receipt.png", "killer dodaj obramowanie do photo.png", "killershot pokaż moje ustawienia"],
  "cs": ["Snímek obrazovky", "Pořídí snímek jednoho monitoru, všech monitorů, obdélníku nebo jednoho okna, i když je zakryté.", "Výpis monitorů a oken", "Zobrazí číslo a velikost každého monitoru a okna, která lze zachytit.", "Najde vaše nejnovější snímky nebo prohledá zašifrovanou knihovnu KillerShot.", "killershot vypiš moje kolekce", "Přečíst text a kódy QR", "killer přečti text v receipt.png", "killer přidej okraj k photo.png", "killershot ukaž moje nastavení"],
  "sl": ["Zajemi zaslon", "Zajemi en zaslon, vse zaslone, pravokotnik ali posamezno okno, tudi če je prekrito.", "Naštej zaslone in okna", "Prikaži številko in velikost vsakega zaslona ter okna, ki jih je mogoče zajeti.", "Poišči svoje najnovejše posnetke ali preišči šifrirano knjižnico KillerShot.", "killershot naštej moje zbirke", "Preberi besedilo in kode QR", "killer preberi besedilo na receipt.png", "killer dodaj obrobo sliki photo.png", "killershot pokaži moje nastavitve"],
  "hu": ["Képernyő rögzítése", "Képet készít egy monitorról, minden monitorról, egy téglalapról vagy egyetlen ablakról, akkor is, ha az ablakot más takarja.", "Monitorok és ablakok listázása", "Megmutatja minden monitor számát és méretét, valamint a rögzíthető ablakokat.", "Megkeresi a legújabb képeit, vagy keres a KillerShot titkosított könyvtárában.", "killershot listázd a gyűjteményeimet", "Szöveg és QR-kódok olvasása", "killer olvasd el a szöveget a receipt.png képen", "killer adj keretet a photo.png képhez", "killershot mutasd a beállításaimat"],
  "tr": ["Ekranı yakala", "Bir monitörün, tüm monitörlerin, bir dikdörtgenin ya da örtülü olsa bile tek bir pencerenin görüntüsünü alır.", "Monitörleri ve pencereleri listele", "Her monitörün numarasını ve boyutunu, ayrıca yakalanabilecek pencereleri gösterir.", "En yeni görüntülerinizi bulur ya da KillerShot'ın şifreli kitaplığında arama yapar.", "killershot koleksiyonlarımı listele", "Metni ve QR kodlarını oku", "killer receipt.png içindeki metni oku", "killer photo.png dosyasına kenarlık ekle", "killershot ayarlarımı göster"],
  "ru": ["Снимок экрана", "Делает снимок одного монитора, всех мониторов, прямоугольника или отдельного окна, даже если оно перекрыто.", "Список мониторов и окон", "Показывает номер и размер каждого монитора, а также окна, доступные для снимка.", "Находит ваши последние снимки или ищет в зашифрованной библиотеке KillerShot.", "killershot покажи список моих коллекций", "Прочитать текст и QR-коды", "killer прочитай текст на receipt.png", "killer добавь рамку к photo.png", "killershot покажи мои настройки"],
  "uk": ["Знімок екрана", "Робить знімок одного монітора, усіх моніторів, прямокутника або окремого вікна, навіть якщо воно перекрите.", "Список моніторів і вікон", "Показує номер і розмір кожного монітора, а також вікна, доступні для знімка.", "Знаходить ваші найновіші знімки або шукає в зашифрованій бібліотеці KillerShot.", "killershot покажи список моїх колекцій", "Прочитати текст і QR-коди", "killer прочитай текст на receipt.png", "killer додай рамку до photo.png", "killershot покажи мої налаштування"],
  "kk": ["Экранды түсіру", "Бір мониторды, барлық мониторды, тіктөртбұрышты немесе жабылып тұрса да жеке терезені түсіреді.", "Мониторлар мен терезелер тізімі", "Әр монитордың нөмірі мен өлшемін және түсіруге болатын терезелерді көрсетеді.", "Ең жаңа түсірілімдеріңізді табады немесе KillerShot шифрланған кітапханасынан іздейді.", "killershot жинақтарымның тізімін көрсет", "Мәтін мен QR кодтарын оқу", "killer receipt.png суретіндегі мәтінді оқы", "killer photo.png суретіне жиек қос", "killershot баптауларымды көрсет"],
  "vi": ["Chụp màn hình", "Chụp một màn hình, mọi màn hình, một hình chữ nhật hoặc một cửa sổ riêng lẻ, kể cả khi bị che.", "Liệt kê màn hình và cửa sổ", "Hiển thị số thứ tự và kích thước của từng màn hình, cùng các cửa sổ có thể chụp.", "Tìm các ảnh mới nhất của bạn hoặc tìm kiếm trong thư viện được mã hóa của KillerShot.", "killershot liệt kê các bộ sưu tập của tôi", "Đọc văn bản và mã QR", "killer đọc văn bản trong receipt.png", "killer thêm viền cho photo.png", "killershot hiển thị cài đặt của tôi"],
  "id": ["Tangkap layar", "Tangkapan layar satu monitor, semua monitor, persegi panjang, atau satu jendela, bahkan saat tertutup.", "Daftar monitor dan jendela", "Menampilkan nomor dan ukuran setiap monitor, serta jendela yang bisa ditangkap.", "Temukan tangkapan terbaru Anda atau cari di pustaka terenkripsi KillerShot.", "killershot daftar koleksi saya", "Baca teks dan kode QR", "killer baca teks di receipt.png", "killer tambahkan bingkai ke photo.png", "killershot tampilkan pengaturan saya"],
  "ja": ["画面を撮影", "1 台のモニター、すべてのモニター、四角形の範囲、または 1 つのウィンドウを撮影します。隠れているウィンドウも撮影できます。", "モニターとウィンドウの一覧", "各モニターの番号とサイズ、撮影できるウィンドウを表示します。", "最新の画像を見つけるか、KillerShot の暗号化ライブラリを検索します。", "killershot コレクションの一覧を見せて", "テキストと QR コードを読み取る", "killer receipt.png のテキストを読み取って", "killer photo.png に枠線を付けて", "killershot 設定を見せて"],
  "ko": ["화면 캡처", "모니터 하나, 모든 모니터, 사각형, 또는 가려져 있더라도 창 하나를 스크린샷으로 찍습니다.", "모니터와 창 나열", "각 모니터의 번호와 크기, 그리고 캡처할 수 있는 창을 보여 줍니다.", "최신 캡처를 찾거나 KillerShot의 암호화된 라이브러리를 검색합니다.", "killershot 내 컬렉션 목록 보여 줘", "텍스트와 QR 코드 읽기", "killer receipt.png의 텍스트를 읽어 줘", "killer photo.png에 테두리를 추가해 줘", "killershot 내 설정 보여 줘"],
  "zh-cn": ["截取屏幕", "截取一台显示器、所有显示器、一个矩形或单个窗口，即使窗口被遮挡也可以。", "列出显示器和窗口", "显示每台显示器的编号和大小，以及可截取的窗口。", "查找最新的截图，或搜索 KillerShot 加密库。", "killershot 列出我的集合", "读取文字和二维码", "killer 读取 receipt.png 中的文字", "killer 给 photo.png 加边框", "killershot 显示我的设置"],
  "zh": ["擷取螢幕", "擷取一個螢幕、所有螢幕、一個矩形或單一視窗，即使視窗被遮住也可以。", "列出螢幕和視窗", "顯示每個螢幕的編號和大小，以及可擷取的視窗。", "尋找最新的截圖，或搜尋 KillerShot 加密圖庫。", "killershot 列出我的集合", "讀取文字和 QR 碼", "killer 讀取 receipt.png 中的文字", "killer 幫 photo.png 加上邊框", "killershot 顯示我的設定"],
  "bn": ["স্ক্রিনের ছবি তুলুন", "একটি মনিটর, সব মনিটর, একটি আয়তক্ষেত্র বা একটি উইন্ডোর স্ক্রিনশট নেয়, উইন্ডোটি ঢাকা থাকলেও।", "মনিটর ও উইন্ডোর তালিকা", "প্রতিটি মনিটরের নম্বর ও আকার এবং যেসব উইন্ডোর ছবি তোলা যায় সেগুলো দেখায়।", "আপনার সবচেয়ে নতুন ছবিগুলো খুঁজে দেয় বা KillerShot-এর এনক্রিপ্ট করা লাইব্রেরিতে অনুসন্ধান করে।", "killershot আমার কালেকশনগুলোর তালিকা দাও", "লেখা ও QR কোড পড়ুন", "killer receipt.png-এর লেখা পড়ো", "killer photo.png-এ বর্ডার যোগ করো", "killershot আমার সেটিংস দেখাও"],
  "hi": ["स्क्रीन कैप्चर करें", "एक मॉनिटर, हर मॉनिटर, किसी आयत या किसी एक विंडो का स्क्रीनशॉट लेता है, चाहे वह ढकी हुई हो।", "मॉनिटर और विंडो की सूची", "हर मॉनिटर का नंबर और आकार, और कैप्चर की जा सकने वाली विंडो दिखाता है।", "अपने सबसे नए कैप्चर ढूँढें या KillerShot की एन्क्रिप्टेड लाइब्रेरी में खोजें।", "killershot मेरे संग्रहों की सूची दिखाओ", "टेक्स्ट और QR कोड पढ़ें", "killer receipt.png का टेक्स्ट पढ़ो", "killer photo.png में बॉर्डर जोड़ो", "killershot मेरी सेटिंग दिखाओ"],
  "ar": ["التقاط الشاشة", "التقاط لقطة لشاشة واحدة أو لكل الشاشات أو لمستطيل أو لنافذة واحدة، حتى لو كانت مغطاة.", "عرض الشاشات والنوافذ", "عرض رقم كل شاشة وحجمها، والنوافذ التي يمكن التقاطها.", "العثور على أحدث لقطاتك أو البحث في مكتبة KillerShot المشفّرة.", "killershot اعرض مجموعاتي", "قراءة النص ورموز QR", "killer اقرأ النص في receipt.png", "killer أضف إطارًا إلى photo.png", "killershot اعرض إعداداتي"],
  "he": ["צילום המסך", "מצלם מסך אחד, את כל המסכים, מלבן או חלון בודד, גם כשהוא מכוסה.", "רישום מסכים וחלונות", "מציג את המספר והגודל של כל מסך, ואת החלונות שאפשר לצלם.", "מוצא את הצילומים החדשים ביותר שלכם או מחפש בספרייה המוצפנת של KillerShot.", "killershot הצג את האוספים שלי", "קריאת טקסט וקודי QR", "killer קרא את הטקסט ב-receipt.png", "killer הוסף מסגרת ל-photo.png", "killershot הצג את ההגדרות שלי"],
  "fa": ["عکس‌برداری از صفحه", "از یک نمایشگر، همه نمایشگرها، یک مستطیل یا یک پنجره عکس صفحه می‌گیرد، حتی اگر پنجره پوشیده باشد.", "فهرست نمایشگرها و پنجره‌ها", "شماره و اندازه هر نمایشگر و پنجره‌های قابل ثبت را نشان می‌دهد.", "تازه‌ترین عکس‌های شما را پیدا می‌کند یا در کتابخانه رمزگذاری‌شده KillerShot جستجو می‌کند.", "killershot مجموعه‌های من را فهرست کن", "خواندن متن و کدهای QR", "killer متن receipt.png را بخوان", "killer به photo.png حاشیه اضافه کن", "killershot تنظیمات من را نشان بده"],
  "ur": ["اسکرین کیپچر کریں", "ایک مانیٹر، تمام مانیٹرز، کسی مستطیل یا کسی ایک ونڈو کا اسکرین شاٹ لیں، چاہے وہ ڈھکی ہوئی ہو۔", "مانیٹرز اور ونڈوز کی فہرست", "ہر مانیٹر کا نمبر اور سائز، اور کیپچر کی جا سکنے والی ونڈوز دکھاتا ہے۔", "اپنے تازہ ترین کیپچرز تلاش کریں یا KillerShot کی انکرپٹڈ لائبریری میں تلاش کریں۔", "killershot میرے مجموعوں کی فہرست دکھاؤ", "متن اور QR کوڈ پڑھیں", "killer receipt.png کا متن پڑھو", "killer photo.png میں بارڈر شامل کرو", "killershot میری ترتیبات دکھاؤ"]
  };
  Object.keys(cards).forEach(function (locale) {
    if (!I18N[locale]) return;
    cardKeys.forEach(function (key, i) { I18N[locale][key] = cards[locale][i]; });
  });
}());
