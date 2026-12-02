using System;
using System.Collections.Generic;
using System.Globalization;

namespace ClipLine
{
    /// <summary>Multi-language UI strings with live switching (auto + 8 common languages).</summary>
    public static class Loc
    {
        public static readonly string[] SupportedCodes = { "zh-CN", "zh-TW", "en", "ja", "ko", "es", "fr", "de" };

        static string current = DetectSystem();

        public static string Current { get { return current; } }

        public static bool Chinese { get { return current == "zh-CN" || current == "zh-TW"; } }

        public static string DetectSystem()
        {
            try
            {
                var ci = CultureInfo.CurrentUICulture;
                var name = (ci.Name ?? "").ToLowerInvariant();
                var two = (ci.TwoLetterISOLanguageName ?? "").ToLowerInvariant();
                if (two == "zh")
                {
                    if (name.Contains("hant") || name.Contains("tw") || name.Contains("hk") || name.Contains("mo"))
                        return "zh-TW";
                    return "zh-CN";
                }
                if (two == "ja") return "ja";
                if (two == "ko") return "ko";
                if (two == "es") return "es";
                if (two == "fr") return "fr";
                if (two == "de") return "de";
            }
            catch { }
            return "en";
        }

        public static void Apply(string setting)
        {
            if (string.IsNullOrEmpty(setting) || setting.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                current = DetectSystem();
                return;
            }
            foreach (var code in SupportedCodes)
            {
                if (code.Equals(setting, StringComparison.OrdinalIgnoreCase))
                {
                    current = code;
                    return;
                }
            }
            current = DetectSystem();
        }

        public static string NativeName(string code)
        {
            switch (code)
            {
                case "zh-CN": return "简体中文";
                case "zh-TW": return "繁體中文";
                case "en": return "English";
                case "ja": return "日本語";
                case "ko": return "한국어";
                case "es": return "Español";
                case "fr": return "Français";
                case "de": return "Deutsch";
                default: return FollowSystem;
            }
        }

        static string S(string en, string zhCn, string zhTw, string ja, string ko, string es, string fr, string de)
        {
            switch (current)
            {
                case "zh-CN": return zhCn;
                case "zh-TW": return zhTw;
                case "ja": return ja;
                case "ko": return ko;
                case "es": return es;
                case "fr": return fr;
                case "de": return de;
                default: return en;
            }
        }

        public static string T(string en, string zh) { return Chinese ? zh : en; }

        public static string AppName { get { return "ClipLine"; } }

        public static string Hint { get { return S("Take a screenshot and it hangs here", "截个图，它就挂在这里", "截張圖，它就掛在這裡", "スクリーンショットを撮るとここに掛かります", "스크린샷을 찍으면 여기에 걸립니다", "Haz una captura y quedará colgada aquí", "Faites une capture et elle se suspend ici", "Mach einen Screenshot, er hängt dann hier"); } }
        public static string SearchHint { get { return S("Search the line", "搜索这条线", "搜尋這條線", "ラインを検索", "줄에서 검색", "Buscar en la cuerda", "Rechercher sur la ligne", "Auf der Leine suchen"); } }
        public static string Copied { get { return S("Copied", "已复制", "已複製", "コピー済み", "복사됨", "Copiado", "Copié", "Kopiert"); } }
        public static string Copy { get { return S("Copy", "复制", "複製", "コピー", "복사", "Copiar", "Copier", "Kopieren"); } }
        public static string Open { get { return S("Open", "打开", "開啟", "開く", "열기", "Abrir", "Ouvrir", "Öffnen"); } }
        public static string SaveAs { get { return S("Save as...", "另存为…", "另存新檔…", "名前を付けて保存…", "다른 이름으로 저장…", "Guardar como…", "Enregistrer sous…", "Speichern unter…"); } }
        public static string ShowInFolder { get { return S("Show in folder", "在文件夹中显示", "在資料夾中顯示", "フォルダで表示", "폴더에서 보기", "Mostrar en carpeta", "Afficher dans le dossier", "Im Ordner anzeigen"); } }
        public static string Pin { get { return S("Pin", "钉住", "釘選", "ピン留め", "고정", "Fijar", "Épingler", "Anheften"); } }
        public static string Unpin { get { return S("Unpin", "取消钉住", "取消釘選", "ピン留め解除", "고정 해제", "Desfijar", "Désépingler", "Lösen"); } }
        public static string Remove { get { return S("Let it go", "取下", "取下", "外す", "떼어내기", "Quitar", "Retirer", "Abnehmen"); } }
        public static string RemoveMany { get { return S("Let these go", "取下这些", "取下這些", "これらを外す", "선택 항목 떼어내기", "Quitar estos", "Tout retirer", "Diese abnehmen"); } }
        public static string ClearLine { get { return S("Clear the line", "一键取下", "一鍵取下", "すべて外す", "모두 떼어내기", "Vaciar la cuerda", "Tout décrocher", "Leine leeren"); } }
        public static string Reveal { get { return S("Show the line", "显示这条线", "顯示這條線", "ラインを表示", "줄 표시", "Mostrar la cuerda", "Afficher la ligne", "Leine anzeigen"); } }
        public static string KeepDown { get { return S("Keep it down", "一直挂着", "一直掛著", "常に表示", "항상 내려두기", "Mantener bajada", "Garder affichée", "Unten halten"); } }
        public static string Hide { get { return S("Hide the line", "隐藏这条线", "隱藏這條線", "ラインを隠す", "줄 숨기기", "Ocultar la cuerda", "Masquer la ligne", "Leine ausblenden"); } }
        public static string Search { get { return S("Search", "搜索", "搜尋", "検索", "검색", "Buscar", "Rechercher", "Suchen"); } }
        public static string NewNoteMenu { get { return S("New note...", "新便签…", "新增便籤…", "新しいメモ…", "새 메모…", "Nueva nota…", "Nouvelle note…", "Neue Notiz…"); } }
        public static string NewNoteTitle { get { return S("New note", "新便签", "新增便籤", "新しいメモ", "새 메모", "Nueva nota", "Nouvelle note", "Neue Notiz"); } }
        public static string EditNote { get { return S("Edit note", "编辑便签", "編輯便籤", "メモを編集", "메모 편집", "Editar nota", "Modifier la note", "Notiz bearbeiten"); } }
        public static string Cancel { get { return S("Cancel", "取消", "取消", "キャンセル", "취소", "Cancelar", "Annuler", "Abbrechen"); } }
        public static string HangIt { get { return S("Hang it", "挂上去", "掛上去", "掛ける", "걸기", "Colgar", "Accrocher", "Aufhängen"); } }
        public static string Save { get { return S("Save", "保存", "儲存", "保存", "저장", "Guardar", "Enregistrer", "Speichern"); } }
        public static string Menu { get { return S("Menu", "菜单", "選單", "メニュー", "메뉴", "Menú", "Menu", "Menü"); } }
        public static string HangCopied { get { return S("Hang what you copy", "挂上复制的内容", "掛上複製的內容", "コピーしたものを掛ける", "복사한 내용 걸기", "Colgar lo copiado", "Accrocher le copié", "Kopiertes aufhängen"); } }
        public static string Images { get { return S("Images", "图片", "圖片", "画像", "이미지", "Imágenes", "Images", "Bilder"); } }
        public static string Text { get { return S("Text", "文字", "文字", "テキスト", "텍스트", "Texto", "Texte", "Text"); } }
        public static string Links { get { return S("Links", "链接", "連結", "リンク", "링크", "Enlaces", "Liens", "Links"); } }
        public static string KeepOnLine { get { return S("Hang limit", "悬挂数量", "懸掛數量", "保持数", "걸기 개수", "Cantidad", "Nombre affiché", "Anzahl"); } }
        public static string AsManyAsFit { get { return S("Unlimited (scroll)", "不限数量（可滚动）", "不限數量（可捲動）", "無制限（スクロール）", "무제한 (스크롤)", "Sin límite (desplazar)", "Illimité (défiler)", "Unbegrenzt (scrollen)"); } }
        public static string Size { get { return S("Size", "尺寸", "尺寸", "サイズ", "크기", "Tamaño", "Taille", "Größe"); } }
        public static string Small { get { return S("Small", "小", "小", "小", "작게", "Pequeño", "Petit", "Klein"); } }
        public static string Medium { get { return S("Medium", "中", "中", "中", "보통", "Mediano", "Moyen", "Mittel"); } }
        public static string Large { get { return S("Large", "大", "大", "大", "크게", "Grande", "Grand", "Groß"); } }
        public static string Language { get { return S("Language", "语言", "語言", "言語", "언어", "Idioma", "Langue", "Sprache"); } }
        public static string FollowSystem { get { return S("Follow system", "跟随系统", "跟隨系統", "システムに従う", "시스템 언어", "Seguir al sistema", "Langue du système", "Systemsprache"); } }
        public static string Sound { get { return S("Sound", "声音", "聲音", "効果音", "소리", "Sonido", "Son", "Ton"); } }
        public static string Startup { get { return S("Start with Windows", "开机启动", "開機啟動", "Windows起動時に実行", "Windows 시작 시 실행", "Iniciar con Windows", "Démarrer avec Windows", "Mit Windows starten"); } }
        public static string ScreenshotFolderMenu { get { return S("Screenshots folder...", "截图文件夹…", "截圖資料夾…", "スクリーンショットフォルダ…", "스크린샷 폴더…", "Carpeta de capturas…", "Dossier des captures…", "Screenshot-Ordner…"); } }
        public static string PickScreenshotFolder { get { return S("Pick the folder your screenshots land in", "选择截图保存的文件夹", "選擇截圖儲存的資料夾", "スクリーンショットの保存先フォルダを選択", "스크린샷이 저장되는 폴더 선택", "Elige la carpeta de capturas", "Choisissez le dossier des captures", "Ordner für Screenshots wählen"); } }
        public static string Quit { get { return S("Quit ClipLine", "退出 ClipLine", "結束 ClipLine", "ClipLine を終了", "ClipLine 종료", "Salir de ClipLine", "Quitter ClipLine", "ClipLine beenden"); } }
        public static string EmptySearch { get { return S("Nothing matches", "没有匹配的内容", "沒有相符的內容", "一致する項目がありません", "일치하는 항목 없음", "Sin resultados", "Aucun résultat", "Keine Treffer"); } }
        public static string MissingFile { get { return S("Missing file", "文件已不在", "檔案已不在", "ファイルが見つかりません", "파일 없음", "Archivo no encontrado", "Fichier introuvable", "Datei fehlt"); } }
        public static string ImageFilter { get { return S("Image", "图片", "圖片", "画像", "이미지", "Imagen", "Image", "Bild"); } }
        public static string AllFilesFilter { get { return S("All files", "所有文件", "所有檔案", "すべてのファイル", "모든 파일", "Todos los archivos", "Tous les fichiers", "Alle Dateien"); } }
        public static string GoneFromTrash { get { return S("That picture is gone from the trash", "那张图片已经不在回收站里了", "那張圖片已經不在回收桶裡了", "その画像はゴミ箱から消えました", "해당 이미지가 휴지통에 없습니다", "Esa imagen ya no está en la papelera", "Cette image n'est plus dans la corbeille", "Das Bild ist nicht mehr im Papierkorb"); } }
        public static string FolderMissing { get { return S("That folder could not be watched", "无法监视该文件夹", "無法監視該資料夾", "そのフォルダを監視できません", "해당 폴더를 감시할 수 없습니다", "No se pudo vigilar esa carpeta", "Impossible de surveiller ce dossier", "Ordner kann nicht überwacht werden"); } }

        // ---- the first-run offer ---------------------------------------------

        public static string CopyOfferTitle { get { return S("Hang what you copy too?", "复制的东西也挂上来？", "複製的東西也掛上來？", "コピーした内容も掛けますか？", "복사한 내용도 걸어둘까요?", "¿Colgar también lo que copies?", "Accrocher aussi ce que vous copiez ?", "Kopiertes auch aufhängen?"); } }
        public static string CopyOfferBody
        {
            get
            {
                return S(
                    "Images, text and links you copy can hang on the line as well: text as a note, a link with its site. They stay on this PC, and nothing is ever kept from a password field.",
                    "你复制的图片、文字和链接也可以挂到线上：文字变成便签，链接带着它的网站。它们只留在这台电脑上，密码框里的内容永远不会被记下来。",
                    "你複製的圖片、文字和連結也可以掛到線上：文字變成便籤，連結帶著它的網站。它們只留在這台電腦上，密碼欄裡的內容永遠不會被記下來。",
                    "コピーした画像・テキスト・リンクもラインに掛けられます。データはこのPC内にのみ保存され、パスワード欄の内容は一切記録されません。",
                    "복사한 이미지, 텍스트, 링크도 줄에 걸 수 있습니다. 모든 데이터는 이 PC에만 저장되며 비밀번호 입력란의 내용은 절대 기록되지 않습니다.",
                    "Las imágenes, textos y enlaces que copies también se colgarán en la cuerda. Todo permanece en este PC y nunca se guardan contraseñas.",
                    "Les images, textes et liens copiés peuvent aussi se suspendre sur la ligne. Tout reste sur ce PC et aucun mot de passe n'est enregistré.",
                    "Kopierte Bilder, Texte und Links können ebenfalls aufgehängt werden. Alles bleibt lokal auf diesem PC, Passwörter werden nie gespeichert.");
            }
        }
        public static string CopyOfferFoot
        {
            get
            {
                return S(
                    "Change this anytime under \"Hang what you copy\" in the tray menu.",
                    "随时可以在托盘菜单的“挂上复制的内容”里改。",
                    "隨時可以在系統匣選單的「掛上複製的內容」裡修改。",
                    "トレイメニューの「コピーしたものを掛ける」からいつでも変更できます。",
                    "트레이 메뉴의 '복사한 내용 걸기'에서 언제든 변경할 수 있습니다.",
                    "Puedes cambiarlo en cualquier momento desde el menú de la bandeja.",
                    "Modifiable à tout moment depuis le menu de la barre d'état.",
                    "Jederzeit im Tray-Menü unter „Kopiertes aufhängen“ änderbar.");
            }
        }
        public static string TurnOn { get { return S("Turn on", "开启", "開啟", "オンにする", "켜기", "Activar", "Activer", "Aktivieren"); } }
        public static string NotNow { get { return S("Not now", "先不用", "先不用", "今はしない", "나중에", "Ahora no", "Plus tard", "Später"); } }
        public static string OpenAtLogin { get { return S("Open at login", "开机时启动", "開機時啟動", "ログイン時に起動", "로그인 시 실행", "Abrir al iniciar sesión", "Ouvrir à la connexion", "Bei Anmeldung starten"); } }
        public static string WatchFolders { get { return S("Watch these folders", "监视这些文件夹", "監視這些資料夾", "監視するフォルダ", "감시할 폴더", "Vigilar estas carpetas", "Surveiller ces dossiers", "Überwachte Ordner"); } }
        public static string AddFolder { get { return S("Add another folder...", "再添加一个文件夹…", "再新增一個資料夾…", "フォルダを追加…", "폴더 추가…", "Añadir otra carpeta…", "Ajouter un dossier…", "Weiteren Ordner hinzufügen…"); } }
        public static string StopWatching { get { return S("stop watching", "不再监视", "不再監視", "監視を停止", "감시 중지", "dejar de vigilar", "arrêter la surveillance", "nicht mehr überwachen"); } }
        public static string PickExtraFolder { get { return S("Pick another folder your screenshots land in", "选择另一个截图保存的文件夹", "選擇另一個截圖儲存的資料夾", "スクリーンショットが保存される別のフォルダを選択", "스크린샷이 저장되는 다른 폴더 선택", "Elige otra carpeta de capturas", "Choisissez un autre dossier de captures", "Weiteren Screenshot-Ordner wählen"); } }
    }
}
