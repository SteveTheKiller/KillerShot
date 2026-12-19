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
}());
