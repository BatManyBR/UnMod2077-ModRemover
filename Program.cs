// =====================================================================================
//  UnMod 2077 [v3.0]      (na interface: "MOD REMOVER")  -  por BatMany
//  Arquivo único e auto-contido: Main + Idiomas + ComboBox temático + MainForm.
//
//  Recursos:
//   - Detecção do jogo (Steam, GOG e Epic)
//   - Seleção múltipla de .zip, .rar e .7z (botão ou arrastar e soltar) - requer o pacote NuGet SharpCompress
//   - Verificador de instalação em lote (Mod Instalado / Mod não Instalado) + detecção de conflitos
//   - Remoção com backup datado em <jogo>\Mod_Remover_Backup\<AAAAMMDD_HHMMSS> + limpeza de pastas vazias
//     (v3.0 corrigida: confere o backup, tenta apagar até 3 vezes e CONFIRMA que o original sumiu)
//   - Restaurar do backup (apaga o backup usado) | Limpar todos os backups | Iniciar o jogo
//   - 6 idiomas (PT, EN, ES, RU, ZH, JA) e 2 temas (Escuro/Netrunner, Claro/Corporativo)
//
//  Alvo: .NET 8 (Windows Forms) + pacote NuGet SharpCompress 0.49.1.
//  Arquivo único: o ícone já está embutido (Embutidos). Se existir um "icon.ico" ao lado do .exe, ele tem prioridade.
//  Para gerar UM ÚNICO .exe use "Publicar" (veja o .csproj que acompanha este arquivo).
// =====================================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using SharpCompress.Archives;   // NuGet: SharpCompress (lê .zip, .rar e .7z)

namespace CyberpunkModRemover
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    /// <summary>
    /// Recursos embutidos no próprio programa (assim ele funciona como um único arquivo, sem precisar do icon.ico ao lado).
    /// O ícone abaixo é o escudo cibernético em base64 (tamanhos 16 a 64 px).
    /// </summary>
    internal static class Embutidos
    {
        private static Stream AbrirIcone()
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            foreach (string nome in asm.GetManifestResourceNames())
                if (nome.EndsWith("icon.ico", StringComparison.OrdinalIgnoreCase))
                    return asm.GetManifestResourceStream(nome);
            return null;
        }

        public static Icon CarregarIcone()
        {
            using (var s = AbrirIcone())
                return s != null ? new Icon(s) : null;
        }

        public static Bitmap CarregarLogo()
        {
            using (var s = AbrirIcone())
                return s != null ? new Icon(s, 128, 128).ToBitmap() : null;
        }
    }

    /// <summary>
    /// Sistema de idiomas: tabela chave -> 6 traduções (0=PT, 1=EN, 2=ES, 3=RU, 4=ZH, 5=JA).
    /// Para adicionar/alterar um texto, basta editar a linha correspondente abaixo.
    /// </summary>
    internal static class Idiomas
    {
        public static int Atual = 0;

        public static readonly string[] Nomes =
        {
            "Português (Brasil)", "Inglês (English)", "Espanhol (Español)",
            "Russo (Русский)", "Chinês Simplificado (简体中文)", "Japonês (日本語)"
        };

        /// <summary>Escolhe o idioma inicial pelo idioma do Windows (padrão: inglês).</summary>
        public static int DetectarDoSistema()
        {
            switch (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant())
            {
                case "pt": return 0;
                case "en": return 1;
                case "es": return 2;
                case "ru": return 3;
                case "zh": return 4;
                case "ja": return 5;
                default: return 1;
            }
        }

        /// <summary>Fonte adequada ao idioma (Consolas não possui ideogramas chineses/japoneses).</summary>
        public static string FamiliaFonte()
        {
            if (Atual == 4) return "Microsoft YaHei UI";
            if (Atual == 5) return "Yu Gothic UI";
            return "Consolas";
        }

        public static string T(string chave)
        {
            string[] v;
            if (Tx.TryGetValue(chave, out v) && Atual >= 0 && Atual < v.Length) return v[Atual];
            return chave;
        }

        //                                  PT, EN, ES, RU, ZH, JA
        private static readonly Dictionary<string, string[]> Tx = new Dictionary<string, string[]>
        {
            { "sub", new[] { "> remoção segura de mods por arquivo .zip / .rar / .7z  |  backup automático ativado", "> safe mod removal via .zip / .rar / .7z file  |  automatic backup enabled", "> eliminación segura de mods por .zip / .rar / .7z  |  copia de seguridad automática", "> безопасное удаление модов из .zip / .rar / .7z  |  автоматический бэкап", "> 通过 .zip / .rar / .7z 文件安全移除模组  |  已启用自动备份", "> .zip / .rar / .7zファイルによる安全なMOD削除  |  自動バックアップ有効" } },
            { "lbl_jogo", new[] { "[1] PASTA DO JOGO", "[1] GAME FOLDER", "[1] CARPETA DEL JUEGO", "[1] ПАПКА ИГРЫ", "[1] 游戏文件夹", "[1] ゲームフォルダ" } },
            { "btn_detectar", new[] { "AUTO-DETECTAR", "AUTO-DETECT", "AUTODETECTAR", "АВТОПОИСК", "自动检测", "自動検出" } },
            { "btn_procurar", new[] { "PROCURAR...", "BROWSE...", "EXPLORAR...", "ОБЗОР...", "浏览...", "参照..." } },
            { "btn_zip", new[] { "SELECIONAR MOD(S)", "SELECT MOD(S)", "ELEGIR MOD(S)", "ВЫБРАТЬ МОДЫ", "选择模组文件", "MODを選択（複数可）" } },
            { "chk_sim", new[] { "Ativar modo simulação", "Enable simulation mode", "Activar modo simulación", "Включить режим симуляции", "启用模拟模式", "シミュレーションモードを有効にする" } },
            { "btn_verificar", new[] { "Verificar se o Mod está Instalado", "Check if the Mod is Installed", "Verificar si el Mod está Instalado", "Проверить установку мода", "检查模组是否已安装", "MODのインストール状況を確認" } },
            { "btn_restaurar", new[] { "Restaurar do Backup", "Restore from Backup", "Restaurar desde Copia", "Восстановить из бэкапа", "从备份恢复", "バックアップから復元" } },
            { "btn_remover", new[] { "REMOVER MOD", "REMOVE MOD", "ELIMINAR MOD", "УДАЛИТЬ МОД", "移除模组", "MODを削除" } },
            { "status_idle", new[] { "Aguardando...", "Waiting...", "En espera...", "Ожидание...", "等待中...", "待機中..." } },
            { "lbl_terminal", new[] { "TERMINAL //", "TERMINAL //", "TERMINAL //", "ТЕРМИНАЛ //", "终端 //", "ターミナル //" } },
            { "lbl_idioma", new[] { "IDIOMA //", "LANGUAGE //", "IDIOMA //", "ЯЗЫК //", "语言 //", "言語 //" } },
            { "sec_arquivos", new[] { "ARQUIVOS & SELEÇÃO", "FILES & SELECTION", "ARCHIVOS Y SELECCIÓN", "ФАЙЛЫ И ВЫБОР", "文件与选择", "ファイルと選択" } },
            { "sec_remocao", new[] { "REMOÇÃO", "REMOVAL", "ELIMINACIÓN", "УДАЛЕНИЕ", "移除", "削除" } },
            { "sec_verif", new[] { "VERIFICAÇÃO", "VERIFICATION", "VERIFICACIÓN", "ПРОВЕРКА", "验证", "検証" } },
            { "sec_backup", new[] { "BACKUP", "BACKUP", "COPIA DE SEGURIDAD", "БЭКАП", "备份", "バックアップ" } },
            { "sec_executar", new[] { "EXECUTAR JOGO", "LAUNCH GAME", "EJECUTAR JUEGO", "ЗАПУСК ИГРЫ", "启动游戏", "ゲーム起動" } },
            { "tema_claro", new[] { "Modo Claro", "Light Mode", "Modo Claro", "Светлая тема", "浅色模式", "ライトモード" } },
            { "tema_escuro", new[] { "Modo Escuro", "Dark Mode", "Modo Oscuro", "Тёмная тема", "深色模式", "ダークモード" } },
            { "log_tema", new[] { "Tema alterado para: {0}", "Theme changed to: {0}", "Tema cambiado a: {0}", "Тема изменена на: {0}", "主题已切换为：{0}", "テーマを変更しました: {0}" } },
            { "mod_instalado", new[] { "Mod Instalado", "Mod Installed", "Mod Instalado", "Мод установлен", "模组已安装", "MODはインストール済み" } },
            { "mod_nao_instalado", new[] { "Mod não Instalado", "Mod Not Installed", "Mod no Instalado", "Мод не установлен", "模组未安装", "MODは未インストール" } },
            { "mod_restaurado", new[] { "Mod Restaurado com Sucesso e Backup Limpo!", "Mod Restored Successfully and Backup Cleaned!", "¡Mod Restaurado con Éxito y Copia de Seguridad Limpiada!", "Мод успешно восстановлен, резервная копия удалена!", "模组已成功恢复，备份已清理！", "MODの復元に成功し、バックアップを削除しました！" } },
            { "log_init", new[] { "UnMod 2077 [v3.0] inicializado.", "UnMod 2077 [v3.0] initialized.", "UnMod 2077 [v3.0] iniciado.", "UnMod 2077 [v3.0] запущен.", "UnMod 2077 [v3.0] 已启动。", "UnMod 2077 [v3.0] を起動しました。" } },
            { "log_idioma", new[] { "Idioma alterado para: {0}", "Language changed to: {0}", "Idioma cambiado a: {0}", "Язык изменён на: {0}", "语言已切换为：{0}", "言語を変更しました: {0}" } },
            { "log_procurando", new[] { "Procurando instalação do Cyberpunk 2077 (Steam / GOG / Epic)...", "Searching for Cyberpunk 2077 installation (Steam / GOG / Epic)...", "Buscando la instalación de Cyberpunk 2077 (Steam / GOG / Epic)...", "Поиск установки Cyberpunk 2077 (Steam / GOG / Epic)...", "正在查找 Cyberpunk 2077 安装位置（Steam / GOG / Epic）...", "Cyberpunk 2077 のインストール先を検索中 (Steam / GOG / Epic)..." } },
            { "log_jogo_ok", new[] { "Jogo encontrado: {0}", "Game found: {0}", "Juego encontrado: {0}", "Игра найдена: {0}", "已找到游戏：{0}", "ゲームが見つかりました: {0}" } },
            { "log_jogo_nao", new[] { "[AVISO] Não encontrei o jogo automaticamente. Use 'PROCURAR...'.", "[WARNING] Could not find the game automatically. Use 'BROWSE...'.", "[AVISO] No se encontró el juego automáticamente. Use 'EXPLORAR...'.", "[ВНИМАНИЕ] Игра не найдена автоматически. Нажмите 'ОБЗОР...'.", "[警告] 未能自动找到游戏。请使用“浏览...”。", "[警告] ゲームを自動検出できませんでした。「参照...」を使用してください。" } },
            { "msg_jogo_nao", new[] { "Jogo não encontrado automaticamente (Steam, GOG ou Epic). Selecione a pasta manualmente.", "Game not found automatically (Steam, GOG or Epic). Please select the folder manually.", "Juego no encontrado automáticamente (Steam, GOG o Epic). Seleccione la carpeta manualmente.", "Игра не найдена автоматически (Steam, GOG или Epic). Выберите папку вручную.", "未能自动找到游戏（Steam、GOG 或 Epic）。请手动选择文件夹。", "ゲームを自動検出できませんでした（Steam、GOG、Epic）。フォルダを手動で選択してください。" } },
            { "cap_deteccao", new[] { "Detecção", "Detection", "Detección", "Обнаружение", "检测", "検出" } },
            { "dlg_pasta", new[] { "Selecione a pasta raiz do Cyberpunk 2077 (que contém 'bin' e 'archive')", "Select the Cyberpunk 2077 root folder (containing 'bin' and 'archive')", "Seleccione la carpeta raíz de Cyberpunk 2077 (que contiene 'bin' y 'archive')", "Выберите корневую папку Cyberpunk 2077 (содержащую 'bin' и 'archive')", "请选择 Cyberpunk 2077 根文件夹（包含 'bin' 和 'archive'）", "Cyberpunk 2077 のルートフォルダ（'bin' と 'archive' を含む）を選択してください" } },
            { "msg_pasta_inv", new[] { "Essa pasta não parece ser do Cyberpunk 2077 (falta bin\\x64\\Cyberpunk2077.exe).", "This folder does not look like Cyberpunk 2077 (bin\\x64\\Cyberpunk2077.exe is missing).", "Esta carpeta no parece ser de Cyberpunk 2077 (falta bin\\x64\\Cyberpunk2077.exe).", "Эта папка не похожа на папку Cyberpunk 2077 (отсутствует bin\\x64\\Cyberpunk2077.exe).", "此文件夹似乎不是 Cyberpunk 2077 的目录（缺少 bin\\x64\\Cyberpunk2077.exe）。", "このフォルダは Cyberpunk 2077 のものではないようです（bin\\x64\\Cyberpunk2077.exe がありません）。" } },
            { "cap_pasta_inv", new[] { "Pasta inválida", "Invalid folder", "Carpeta no válida", "Неверная папка", "无效文件夹", "無効なフォルダ" } },
            { "log_pasta_manual", new[] { "Pasta do jogo definida: {0}", "Game folder set: {0}", "Carpeta del juego definida: {0}", "Папка игры указана: {0}", "已设置游戏文件夹：{0}", "ゲームフォルダを設定しました: {0}" } },
            { "cap_pasta_jogo", new[] { "Pasta do jogo", "Game folder", "Carpeta del juego", "Папка игры", "游戏文件夹", "ゲームフォルダ" } },
            { "log_err_pasta", new[] { "[ERRO] Defina primeiro uma pasta de jogo válida.", "[ERROR] Please set a valid game folder first.", "[ERROR] Defina primero una carpeta de juego válida.", "[ОШИБКА] Сначала укажите допустимую папку игры.", "[错误] 请先设置有效的游戏文件夹。", "[エラー] 先に有効なゲームフォルダを指定してください。" } },
            { "log_fatal", new[] { "[ERRO FATAL] {0}", "[FATAL ERROR] {0}", "[ERROR FATAL] {0}", "[КРИТИЧЕСКАЯ ОШИБКА] {0}", "[严重错误] {0}", "[致命的エラー] {0}" } },
            { "log_falha", new[] { "[FALHA] {0} : {1}", "[FAILED] {0} : {1}", "[FALLO] {0} : {1}", "[СБОЙ] {0} : {1}", "[失败] {0} : {1}", "[失敗] {0} : {1}" } },
            { "cap_conf", new[] { "Confirmação", "Confirmation", "Confirmación", "Подтверждение", "确认", "確認" } },
            { "cap_jogo_aberto", new[] { "Jogo aberto", "Game running", "Juego en ejecución", "Игра запущена", "游戏正在运行", "ゲーム実行中" } },
            { "st_concluido", new[] { "Concluído.", "Done.", "Completado.", "Готово.", "已完成。", "完了しました。" } },
            { "filtro_zip", new[] { "Arquivos de mod (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z", "Mod files (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z", "Archivos de mod (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z", "Файлы модов (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z", "模组文件 (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z", "MODファイル (*.zip;*.rar;*.7z)|*.zip;*.rar;*.7z|ZIP (*.zip)|*.zip|RAR (*.rar)|*.rar|7-Zip (*.7z)|*.7z" } },
            { "dlg_zip", new[] { "Selecione o arquivo original do mod (.zip, .rar ou .7z)", "Select the original mod file (.zip, .rar or .7z)", "Seleccione el archivo original del mod (.zip, .rar o .7z)", "Выберите исходный файл мода (.zip, .rar или .7z)", "请选择模组的原始文件（.zip、.rar 或 .7z）", "MODの元のファイル（.zip、.rar、.7z）を選択してください" } },
            { "log_ignorado", new[] { "Arquivo ignorado: use um arquivo .zip, .rar ou .7z.", "File ignored: use a .zip, .rar or .7z file.", "Archivo ignorado: use un archivo .zip, .rar o .7z.", "Файл пропущен: используйте файл .zip, .rar или .7z.", "已忽略该文件：请使用 .zip、.rar 或 .7z 文件。", "ファイルを無視しました: .zip、.rar、.7zファイルを使用してください。" } },
            { "log_analisando", new[] { "Analisando arquivo: {0}", "Analyzing file: {0}", "Analizando archivo: {0}", "Анализ файла: {0}", "正在分析文件：{0}", "ファイルを解析中: {0}" } },
            { "log_zip_resumo", new[] { "Arquivos no pacote: {0}  |  instalados no jogo: {1}", "Files in package: {0}  |  installed in game: {1}", "Archivos en el paquete: {0}  |  instalados en el juego: {1}", "Файлов в архиве: {0}  |  установлено в игре: {1}", "压缩包内文件数：{0}  |  已安装到游戏：{1}", "パッケージ内のファイル: {0}  |  ゲームに導入済み: {1}" } },
            { "log_e_mais", new[] { "   ... e mais {0} arquivos.", "   ... and {0} more files.", "   ... y {0} archivos más.", "   ... и ещё {0} файл(ов).", "   ... 以及另外 {0} 个文件。", "   ... ほか {0} 個のファイル。" } },
            { "log_nada", new[] { "Nada para remover: nenhum arquivo dos mods selecionados está no jogo.", "Nothing to remove: none of the selected mods' files are in the game.", "Nada que eliminar: ningún archivo de los mods seleccionados está en el juego.", "Удалять нечего: файлов выбранных модов в игре нет.", "没有可移除的内容：所选模组的文件均不在游戏中。", "削除するものはありません: 選択したMODのファイルはゲームにありません。" } },
            { "log_err_zip", new[] { "[ERRO] Falha ao ler o arquivo: {0}", "[ERROR] Failed to read the file: {0}", "[ERROR] Error al leer el archivo: {0}", "[ОШИБКА] Не удалось прочитать файл: {0}", "[错误] 读取文件失败：{0}", "[エラー] ファイルの読み込みに失敗しました: {0}" } },
            { "dlg_verificar", new[] { "Selecione o arquivo do mod que você baixou", "Select the mod file you downloaded", "Seleccione el archivo del mod que descargó", "Выберите скачанный файл мода", "请选择您下载的模组文件", "ダウンロードしたMODファイルを選択してください" } },
            { "st_verificando", new[] { "Verificando arquivos do mod...", "Checking mod files...", "Verificando archivos del mod...", "Проверка файлов мода...", "正在检查模组文件...", "MODファイルを確認中..." } },
            { "log_presente", new[] { "[PRESENTE] -> {0}", "[PRESENT] -> {0}", "[PRESENTE] -> {0}", "[ЕСТЬ] -> {0}", "[存在] -> {0}", "[あり] -> {0}" } },
            { "log_ausente", new[] { "[AUSENTE] -> {0}", "[MISSING] -> {0}", "[AUSENTE] -> {0}", "[ОТСУТСТВУЕТ] -> {0}", "[缺失] -> {0}", "[なし] -> {0}" } },
            { "log_resumo_ver", new[] { "Resumo: {0} arquivo(s) no mod | {1} presente(s) | {2} ausente(s).", "Summary: {0} file(s) in mod | {1} present | {2} missing.", "Resumen: {0} archivo(s) en el mod | {1} presente(s) | {2} ausente(s).", "Итого: файлов в моде — {0} | есть — {1} | отсутствует — {2}.", "摘要：模组共 {0} 个文件 | {1} 个存在 | {2} 个缺失。", "概要: MOD内 {0} 個 | あり {1} 個 | なし {2} 個。" } },
            { "st_ver_ok", new[] { "Verificação concluída.", "Check complete.", "Verificación completada.", "Проверка завершена.", "检查完成。", "確認が完了しました。" } },
            { "msg_aberto_rest", new[] { "O Cyberpunk 2077 está em execução. Feche o jogo antes de restaurar mods.", "Cyberpunk 2077 is running. Close the game before restoring mods.", "Cyberpunk 2077 se está ejecutando. Cierre el juego antes de restaurar mods.", "Cyberpunk 2077 запущена. Закройте игру перед восстановлением модов.", "Cyberpunk 2077 正在运行。恢复模组前请先关闭游戏。", "Cyberpunk 2077 が実行中です。MODを復元する前にゲームを終了してください。" } },
            { "dlg_backup", new[] { "Selecione a pasta de backup que deseja restaurar (dentro de Mod_Remover_Backup)", "Select the backup folder you want to restore (inside Mod_Remover_Backup)", "Seleccione la carpeta de copia que desea restaurar (dentro de Mod_Remover_Backup)", "Выберите папку резервной копии для восстановления (внутри Mod_Remover_Backup)", "请选择要恢复的备份文件夹（位于 Mod_Remover_Backup 内）", "復元するバックアップフォルダ（Mod_Remover_Backup 内）を選択してください" } },
            { "log_backup_inv", new[] { "[ERRO] Pasta inválida. Escolha uma pasta de backup dentro de 'Mod_Remover_Backup' na pasta do jogo.", "[ERROR] Invalid folder. Choose a backup folder inside 'Mod_Remover_Backup' in the game folder.", "[ERROR] Carpeta no válida. Elija una carpeta de copia dentro de 'Mod_Remover_Backup' en la carpeta del juego.", "[ОШИБКА] Неверная папка. Выберите папку копии внутри 'Mod_Remover_Backup' в папке игры.", "[错误] 文件夹无效。请选择游戏文件夹中 'Mod_Remover_Backup' 内的备份文件夹。", "[エラー] 無効なフォルダです。ゲームフォルダ内の 'Mod_Remover_Backup' にあるバックアップフォルダを選択してください。" } },
            { "msg_backup_inv", new[] { "Selecione uma pasta de backup gerada por este programa, localizada em 'Mod_Remover_Backup' dentro da pasta do Cyberpunk 2077.", "Select a backup folder created by this program, located in 'Mod_Remover_Backup' inside the Cyberpunk 2077 folder.", "Seleccione una carpeta de copia creada por este programa, ubicada en 'Mod_Remover_Backup' dentro de la carpeta de Cyberpunk 2077.", "Выберите папку резервной копии, созданную этой программой, из 'Mod_Remover_Backup' внутри папки Cyberpunk 2077.", "请选择由本程序创建、位于 Cyberpunk 2077 文件夹内 'Mod_Remover_Backup' 中的备份文件夹。", "このプログラムが作成し、Cyberpunk 2077 フォルダ内の 'Mod_Remover_Backup' にあるバックアップフォルダを選択してください。" } },
            { "cap_backup_inv", new[] { "Backup inválido", "Invalid backup", "Copia no válida", "Неверная копия", "无效备份", "無効なバックアップ" } },
            { "log_backup_vazio", new[] { "[AVISO] O backup selecionado não contém arquivos para restaurar.", "[WARNING] The selected backup contains no files to restore.", "[AVISO] La copia de seguridad seleccionada no contiene archivos para restaurar.", "[ВНИМАНИЕ] В выбранной резервной копии нет файлов для восстановления.", "[警告] 所选备份中没有可恢复的文件。", "[警告] 選択したバックアップに復元するファイルがありません。" } },
            { "msg_conf_rest", new[] { "Restaurar {0} arquivo(s) de '{1}' para a pasta do jogo?\n\nArquivos existentes com o mesmo nome serão substituídos e, ao final, esta pasta de backup será EXCLUÍDA.", "Restore {0} file(s) from '{1}' to the game folder?\n\nExisting files with the same name will be replaced and, at the end, this backup folder will be DELETED.", "¿Restaurar {0} archivo(s) de '{1}' a la carpeta del juego?\n\nLos archivos existentes con el mismo nombre serán reemplazados y, al final, esta carpeta de copia de seguridad será ELIMINADA.", "Восстановить {0} файл(ов) из '{1}' в папку игры?\n\nСуществующие файлы с тем же именем будут заменены, а по окончании эта папка резервной копии будет УДАЛЕНА.", "要将 '{1}' 中的 {0} 个文件恢复到游戏文件夹吗？\n\n同名的现有文件将被替换，完成后此备份文件夹将被删除。", "'{1}' の {0} 個のファイルをゲームフォルダに復元しますか？\n\n同名の既存ファイルは置き換えられ、完了後にこのバックアップフォルダは削除されます。" } },
            { "log_restaurando_bk", new[] { "Restaurando backup: {0}", "Restoring backup: {0}", "Restaurando copia de seguridad: {0}", "Восстановление резервной копии: {0}", "正在恢复备份：{0}", "バックアップを復元中: {0}" } },
            { "st_restaurando", new[] { "Restaurando {0}/{1} -> {2}", "Restoring {0}/{1} -> {2}", "Restaurando {0}/{1} -> {2}", "Восстановление {0}/{1} -> {2}", "正在恢复 {0}/{1} -> {2}", "復元中 {0}/{1} -> {2}" } },
            { "err_destino", new[] { "Destino fora da pasta do jogo.", "Destination is outside the game folder.", "El destino está fuera de la carpeta del juego.", "Путь назначения находится вне папки игры.", "目标位置在游戏文件夹之外。", "復元先がゲームフォルダの外にあります。" } },
            { "err_tamanho", new[] { "Tamanho do arquivo restaurado difere do backup.", "Restored file size differs from the backup.", "El tamaño del archivo restaurado difiere de la copia.", "Размер восстановленного файла отличается от копии.", "恢复后的文件大小与备份不一致。", "復元したファイルのサイズがバックアップと異なります。" } },
            { "err_tamanho_bk", new[] { "Tamanho do backup difere do original; arquivo NÃO apagado.", "Backup size differs from the original; file NOT deleted.", "El tamaño de la copia difiere del original; archivo NO borrado.", "Размер копии отличается от оригинала; файл НЕ удалён.", "备份大小与原文件不一致；未删除该文件。", "バックアップのサイズが元と異なります。ファイルは削除されませんでした。" } },
            { "err_ainda_existe", new[] { "O arquivo continua na pasta do jogo após a exclusão.", "The file is still in the game folder after deletion.", "El archivo sigue en la carpeta del juego tras borrarlo.", "Файл всё ещё находится в папке игры после удаления.", "删除后文件仍在游戏文件夹中。", "削除後もファイルがゲームフォルダに残っています。" } },
            { "log_verif_final", new[] { "Verificação final: {0} de {1} arquivo(s) ainda presente(s) na pasta do jogo.", "Final check: {0} of {1} file(s) still present in the game folder.", "Verificación final: {0} de {1} archivo(s) aún presente(s) en la carpeta del juego.", "Итоговая проверка: в папке игры осталось файлов — {0} из {1}.", "最终检查：游戏文件夹中仍有 {0}/{1} 个文件。", "最終確認: ゲームフォルダに {0}/{1} 個のファイルが残っています。" } },
            { "log_restaurado", new[] { "[RESTAURADO] -> {0}", "[RESTORED] -> {0}", "[RESTAURADO] -> {0}", "[ВОССТАНОВЛЕНО] -> {0}", "[已恢复] -> {0}", "[復元済み] -> {0}" } },
            { "log_resumo_rest", new[] { "Resumo: {0} arquivo(s) restaurado(s) | {1} falha(s).", "Summary: {0} file(s) restored | {1} failure(s).", "Resumen: {0} archivo(s) restaurado(s) | {1} fallo(s).", "Итого: восстановлено файлов — {0} | сбоев — {1}.", "摘要：已恢复 {0} 个文件 | {1} 个失败。", "概要: {0} 個を復元 | {1} 件失敗。" } },
            { "log_rest_incompleta", new[] { "Restauração incompleta. O backup foi MANTIDO em: {0}", "Restore incomplete. The backup was KEPT at: {0}", "Restauración incompleta. La copia de seguridad se CONSERVÓ en: {0}", "Восстановление не завершено. Резервная копия СОХРАНЕНА в: {0}", "恢复未完成。备份已保留在：{0}", "復元が完了しませんでした。バックアップは次の場所に保持されています: {0}" } },
            { "st_rest_incompleta", new[] { "Restauração incompleta.", "Restore incomplete.", "Restauración incompleta.", "Восстановление не завершено.", "恢复未完成。", "復元が未完了です。" } },
            { "st_limpando_bk", new[] { "Limpando backup...", "Cleaning backup...", "Limpiando copia de seguridad...", "Удаление резервной копии...", "正在清理备份...", "バックアップを削除中..." } },
            { "log_bk_excluido", new[] { "[BACKUP EXCLUÍDO] -> {0}", "[BACKUP DELETED] -> {0}", "[COPIA ELIMINADA] -> {0}", "[КОПИЯ УДАЛЕНА] -> {0}", "[备份已删除] -> {0}", "[バックアップ削除] -> {0}" } },
            { "log_bk_nao_excl", new[] { "[AVISO] Mod restaurado, mas não foi possível excluir o backup: {0}", "[WARNING] Mod restored, but the backup could not be deleted: {0}", "[AVISO] Mod restaurado, pero no se pudo eliminar la copia de seguridad: {0}", "[ВНИМАНИЕ] Мод восстановлен, но удалить резервную копию не удалось: {0}", "[警告] 模组已恢复，但无法删除备份：{0}", "[警告] MODは復元されましたが、バックアップを削除できませんでした: {0}" } },
            { "log_excl_manual", new[] { "Exclua manualmente a pasta: {0}", "Delete the folder manually: {0}", "Elimine manualmente la carpeta: {0}", "Удалите папку вручную: {0}", "请手动删除文件夹：{0}", "フォルダを手動で削除してください: {0}" } },
            { "st_rest_sem_limpar", new[] { "Restaurado (backup não excluído).", "Restored (backup not deleted).", "Restaurado (copia no eliminada).", "Восстановлено (копия не удалена).", "已恢复（备份未删除）。", "復元済み（バックアップは未削除）。" } },
            { "msg_aberto_rem", new[] { "O Cyberpunk 2077 está em execução. Feche o jogo antes de remover mods.", "Cyberpunk 2077 is running. Close the game before removing mods.", "Cyberpunk 2077 se está ejecutando. Cierre el juego antes de eliminar mods.", "Cyberpunk 2077 запущена. Закройте игру перед удалением модов.", "Cyberpunk 2077 正在运行。移除模组前请先关闭游戏。", "Cyberpunk 2077 が実行中です。MODを削除する前にゲームを終了してください。" } },
            { "msg_conf_sim", new[] { "Simular a remoção de {0} arquivo(s)?", "Simulate the removal of {0} file(s)?", "¿Simular la eliminación de {0} archivo(s)?", "Симулировать удаление {0} файл(ов)?", "要模拟移除 {0} 个文件吗？", "{0} 個のファイルの削除をシミュレーションしますか？" } },
            { "msg_conf_rem", new[] { "Remover {0} arquivo(s) do jogo?\n\nUm backup será criado automaticamente antes da exclusão.", "Remove {0} file(s) from the game?\n\nA backup will be created automatically before deletion.", "¿Eliminar {0} archivo(s) del juego?\n\nSe creará una copia de seguridad automática antes de borrar.", "Удалить {0} файл(ов) из игры?\n\nПеред удалением автоматически будет создана резервная копия.", "要从游戏中移除 {0} 个文件吗？\n\n删除前将自动创建备份。", "ゲームから {0} 個のファイルを削除しますか？\n\n削除前に自動的にバックアップが作成されます。" } },
            { "log_bk_criada", new[] { "[BACKUP] Pasta criada: {0}", "[BACKUP] Folder created: {0}", "[COPIA] Carpeta creada: {0}", "[РЕЗЕРВ] Папка создана: {0}", "[备份] 已创建文件夹：{0}", "[バックアップ] フォルダを作成しました: {0}" } },
            { "log_sim_aviso", new[] { "[SIMULAÇÃO] Nenhum arquivo será alterado.", "[SIMULATION] No files will be changed.", "[SIMULACIÓN] Ningún archivo será modificado.", "[СИМУЛЯЦИЯ] Файлы изменены не будут.", "[模拟] 不会更改任何文件。", "[シミュレーション] ファイルは変更されません。" } },
            { "st_processando", new[] { "Processando {0}/{1} -> {2}", "Processing {0}/{1} -> {2}", "Procesando {0}/{1} -> {2}", "Обработка {0}/{1} -> {2}", "正在处理 {0}/{1} -> {2}", "処理中 {0}/{1} -> {2}" } },
            { "log_seria", new[] { "Seria removido: {0}", "Would remove: {0}", "Se eliminaría: {0}", "Было бы удалено: {0}", "将被移除：{0}", "削除予定: {0}" } },
            { "log_removido", new[] { "[REMOVIDO COM BACKUP] -> {0}", "[REMOVED WITH BACKUP] -> {0}", "[ELIMINADO CON COPIA] -> {0}", "[УДАЛЕНО С РЕЗЕРВОМ] -> {0}", "[已备份并移除] -> {0}", "[バックアップ後に削除] -> {0}" } },
            { "st_limpando", new[] { "Limpando pastas vazias...", "Cleaning empty folders...", "Limpiando carpetas vacías...", "Удаление пустых папок...", "正在清理空文件夹...", "空フォルダを整理中..." } },
            { "log_concluido_sim", new[] { "CONCLUÍDO: {0} arquivo(s) simulados, {1} falha(s), {2} pasta(s) vazia(s) excluída(s).", "DONE: {0} file(s) simulated, {1} failure(s), {2} empty folder(s) deleted.", "COMPLETADO: {0} archivo(s) simulados, {1} fallo(s), {2} carpeta(s) vacía(s) eliminada(s).", "ГОТОВО: смоделировано файлов — {0}, сбоев — {1}, удалено пустых папок — {2}.", "完成：模拟 {0} 个文件，{1} 个失败，删除 {2} 个空文件夹。", "完了: {0} 個をシミュレーション、{1} 件失敗、空フォルダ {2} 個を削除。" } },
            { "log_concluido_rem", new[] { "CONCLUÍDO: {0} arquivo(s) removidos, {1} falha(s), {2} pasta(s) vazia(s) excluída(s).", "DONE: {0} file(s) removed, {1} failure(s), {2} empty folder(s) deleted.", "COMPLETADO: {0} archivo(s) eliminados, {1} fallo(s), {2} carpeta(s) vacía(s) eliminada(s).", "ГОТОВО: удалено файлов — {0}, сбоев — {1}, удалено пустых папок — {2}.", "完成：移除 {0} 个文件，{1} 个失败，删除 {2} 个空文件夹。", "完了: {0} 個を削除、{1} 件失敗、空フォルダ {2} 個を削除。" } },
            { "log_bk_em", new[] { "Backup em: {0}", "Backup at: {0}", "Copia en: {0}", "Резервная копия: {0}", "备份位置：{0}", "バックアップ先: {0}" } },
            { "log_pasta_orfa", new[] { "[PASTA ÓRFÃ EXCLUÍDA] -> {0}", "[ORPHAN FOLDER DELETED] -> {0}", "[CARPETA HUÉRFANA ELIMINADA] -> {0}", "[ПУСТАЯ ПАПКА УДАЛЕНА] -> {0}", "[已删除空文件夹] -> {0}", "[空フォルダを削除] -> {0}" } },
            { "log_falha_pasta", new[] { "[FALHA PASTA] {0} : {1}", "[FOLDER FAILED] {0} : {1}", "[FALLO CARPETA] {0} : {1}", "[СБОЙ ПАПКИ] {0} : {1}", "[文件夹失败] {0} : {1}", "[フォルダ失敗] {0} : {1}" } },
            { "leg_sim", new[] { "Nada será apagado nem movido. O terminal apenas mostra o que SERIA removido, para você conferir antes de executar de verdade.", "Nothing will be deleted or moved. The terminal only shows what WOULD be removed, so you can review it before running for real.", "No se borrará ni moverá nada. El terminal solo muestra lo que SE ELIMINARÍA, para que lo revise antes de ejecutarlo de verdad.", "Ничего не будет удалено или перемещено. Терминал лишь покажет, что БЫЛО БЫ удалено, чтобы вы могли проверить перед реальным запуском.", "不会删除或移动任何文件。终端仅显示将被移除的内容，供您在正式执行前检查。", "ファイルの削除や移動は行われません。実行前に確認できるよう、削除される内容のみターミナルに表示します。" } },
            { "box_mod", new[] { "[2] ARQUIVO(S) DO MOD", "[2] MOD FILE(S)", "[2] ARCHIVO(S) DEL MOD", "[2] ФАЙЛ(Ы) МОДА", "[2] 模组文件", "[2] MODファイル" } },
            { "box_sim", new[] { "[3] MODO SIMULAÇÃO", "[3] SIMULATION MODE", "[3] MODO SIMULACIÓN", "[3] РЕЖИМ СИМУЛЯЦИИ", "[3] 模拟模式", "[3] シミュレーションモード" } },
            { "dica_arraste", new[] { "Dica: arraste arquivos .zip, .rar ou .7z para esta janela.", "Tip: drag .zip, .rar or .7z files onto this window.", "Consejo: arrastre archivos .zip, .rar o .7z a esta ventana.", "Совет: перетащите файлы .zip, .rar или .7z в это окно.", "提示：可将 .zip、.rar 或 .7z 文件拖入此窗口。", "ヒント: .zip、.rar、.7zファイルをこのウィンドウにドラッグできます。" } },
            { "n_zips", new[] { "{0} arquivos de mod selecionados", "{0} mod files selected", "{0} archivos de mod seleccionados", "Выбрано файлов модов: {0}", "已选择 {0} 个模组文件", "{0} 個のMODファイルを選択中" } },
            { "sem_zip", new[] { "(nenhum arquivo selecionado)", "(no file selected)", "(ningún archivo seleccionado)", "(файл не выбран)", "（未选择文件）", "（ファイル未選択）" } },
            { "btn_iniciar", new[] { "Iniciar Cyberpunk 2077", "Launch Cyberpunk 2077", "Iniciar Cyberpunk 2077", "Запустить Cyberpunk 2077", "启动 Cyberpunk 2077", "Cyberpunk 2077 を起動" } },
            { "btn_limpar_bk", new[] { "Limpar Todos os Backups", "Clear All Backups", "Borrar Todas las Copias", "Удалить все резервные копии", "清除所有备份", "すべてのバックアップを削除" } },
            { "msg_def_pasta", new[] { "Defina primeiro a pasta do Cyberpunk 2077.", "Set the Cyberpunk 2077 folder first.", "Defina primero la carpeta de Cyberpunk 2077.", "Сначала укажите папку Cyberpunk 2077.", "请先设置 Cyberpunk 2077 文件夹。", "先に Cyberpunk 2077 のフォルダを指定してください。" } },
            { "log_conflito_cab", new[] { "[CONFLITO] {0} arquivo(s) com o mesmo nome em mais de um mod!", "[CONFLICT] {0} file(s) with the same name in more than one mod!", "[CONFLICTO] ¡{0} archivo(s) con el mismo nombre en más de un mod!", "[КОНФЛИКТ] Файлов с одинаковым именем в нескольких модах: {0}!", "[冲突] 有 {0} 个同名文件出现在多个模组中！", "[競合] 複数のMODに同名のファイルが {0} 個あります！" } },
            { "log_conflito_item", new[] { "   [CONFLITO] {0}  <=  {1}", "   [CONFLICT] {0}  <=  {1}", "   [CONFLICTO] {0}  <=  {1}", "   [КОНФЛИКТ] {0}  <=  {1}", "   [冲突] {0}  <=  {1}", "   [競合] {0}  <=  {1}" } },
            { "log_mod_cab", new[] { "=== Mod: {0}  ({1} arquivo(s)) ===", "=== Mod: {0}  ({1} file(s)) ===", "=== Mod: {0}  ({1} archivo(s)) ===", "=== Мод: {0}  (файлов: {1}) ===", "=== 模组：{0}  （{1} 个文件） ===", "=== MOD: {0}  （{1} 個のファイル） ===" } },
            { "log_resumo_lote", new[] { "Resumo: {0} de {1} mod(s) instalado(s).", "Summary: {0} of {1} mod(s) installed.", "Resumen: {0} de {1} mod(s) instalado(s).", "Итого: установлено модов — {0} из {1}.", "摘要：{1} 个模组中已安装 {0} 个。", "結果: {1} 個中 {0} 個のMODがインストール済み。" } },
            { "log_sem_backups", new[] { "[INFO] Nenhum backup encontrado.", "[INFO] No backups found.", "[INFO] No se encontraron copias de seguridad.", "[ИНФО] Резервные копии не найдены.", "[信息] 未找到备份。", "[情報] バックアップが見つかりません。" } },
            { "msg_conf_limpar", new[] { "Excluir PERMANENTEMENTE todos os backups ({0} item(ns), {1})?\n\nEsta ação não pode ser desfeita.", "Permanently delete ALL backups ({0} item(s), {1})?\n\nThis action cannot be undone.", "¿Eliminar PERMANENTEMENTE todas las copias de seguridad ({0} elemento(s), {1})?\n\nEsta acción no se puede deshacer.", "БЕЗВОЗВРАТНО удалить ВСЕ резервные копии (элементов: {0}, {1})?\n\nЭто действие нельзя отменить.", "要永久删除所有备份吗（{0} 项，{1}）？\n\n此操作无法撤销。", "すべてのバックアップ（{0} 件、{1}）を完全に削除しますか？\n\nこの操作は元に戻せません。" } },
            { "st_limpando_bks", new[] { "Limpando todos os backups...", "Clearing all backups...", "Eliminando todas las copias...", "Удаление всех резервных копий...", "正在清除所有备份...", "すべてのバックアップを削除中..." } },
            { "log_bk_raiz_excl", new[] { "[PASTA REMOVIDA] -> {0}", "[FOLDER REMOVED] -> {0}", "[CARPETA ELIMINADA] -> {0}", "[ПАПКА УДАЛЕНА] -> {0}", "[已删除文件夹] -> {0}", "[フォルダ削除] -> {0}" } },
            { "btn_historico", new[] { "Mods Instalados (histórico)", "Installed Mods (history)", "Mods Instalados (historial)", "Установленные моды (история)", "已安装模组（历史）", "インストール済みMOD（履歴）" } },
            { "hist_titulo", new[] { "MODS INSTALADOS", "INSTALLED MODS", "MODS INSTALADOS", "УСТАНОВЛЕННЫЕ МОДЫ", "已安装的模组", "インストール済みMOD" } },
            { "hist_remover", new[] { "REMOVER SELECIONADOS", "REMOVE SELECTED", "ELIMINAR SELECCIONADOS", "УДАЛИТЬ ВЫБРАННЫЕ", "移除所选", "選択したMODを削除" } },
            { "hist_esquecer", new[] { "ESQUECER ENTRADA", "FORGET ENTRY", "OLVIDAR ENTRADA", "ЗАБЫТЬ ЗАПИСЬ", "忘记条目", "履歴から削除" } },
            { "hist_fechar", new[] { "FECHAR", "CLOSE", "CERRAR", "ЗАКРЫТЬ", "关闭", "閉じる" } },
            { "hist_vazio", new[] { "Nenhum mod registrado ainda.\n\nSelecione o arquivo de um mod instalado ou use 'Verificar' para registrá-lo aqui.", "No mods registered yet.\n\nSelect the file of an installed mod or use 'Check' to register it here.", "Aún no hay mods registrados.\n\nSeleccione el archivo de un mod instalado o use 'Verificar' para registrarlo aquí.", "Пока нет зарегистрированных модов.\n\nВыберите файл установленного мода или нажмите 'Проверить', чтобы добавить его сюда.", "尚无已登记的模组。\n\n请选择已安装模组的文件，或使用“检查”将其登记到此处。", "登録されたMODはまだありません。\n\nインストール済みMODのファイルを選択するか、「確認」を使ってここに登録してください。" } },
            { "hist_dica", new[] { "Selecione um ou mais mods. A remoção usa a lista de arquivos salva, sem precisar do arquivo original (.zip, .rar ou .7z).", "Select one or more mods. Removal uses the saved file list, so the original archive (.zip, .rar or .7z) is not needed.", "Seleccione uno o más mods. La eliminación usa la lista de archivos guardada, sin necesitar el archivo original (.zip, .rar o .7z).", "Выберите один или несколько модов. Удаление использует сохранённый список файлов, исходный архив (.zip, .rar или .7z) не нужен.", "请选择一个或多个模组。移除将使用已保存的文件列表，无需原始压缩包（.zip、.rar 或 .7z）。", "MODを1つ以上選択してください。削除は保存済みのファイル一覧を使うため、元のアーカイブ（.zip、.rar、.7z）は不要です。" } },
            { "hist_arqs", new[] { "{0}/{1} arquivo(s)", "{0}/{1} file(s)", "{0}/{1} archivo(s)", "{0}/{1} файл(ов)", "{0}/{1} 个文件", "{0}/{1} 個のファイル" } },
            { "log_hist_registrado", new[] { "[HISTÓRICO] Mod registrado: {0} ({1} arquivo(s))", "[HISTORY] Mod registered: {0} ({1} file(s))", "[HISTORIAL] Mod registrado: {0} ({1} archivo(s))", "[ИСТОРИЯ] Мод зарегистрирован: {0} (файлов: {1})", "[历史] 已登记模组：{0}（{1} 个文件）", "[履歴] MODを登録しました: {0}（{1} 個のファイル）" } },
            { "log_hist_esquecido", new[] { "[HISTÓRICO] Entrada removida: {0}", "[HISTORY] Entry removed: {0}", "[HISTORIAL] Entrada eliminada: {0}", "[ИСТОРИЯ] Запись удалена: {0}", "[历史] 已移除条目：{0}", "[履歴] エントリを削除しました: {0}" } },
            { "msg_hist_esquecer", new[] { "Esquecer {0} entrada(s) do histórico?\n\nOs arquivos do jogo NÃO serão apagados.", "Forget {0} entry(ies) from the history?\n\nThe game files will NOT be deleted.", "¿Olvidar {0} entrada(s) del historial?\n\nLos archivos del juego NO se borrarán.", "Забыть записей в истории: {0}?\n\nФайлы игры удалены НЕ будут.", "要从历史中忘记 {0} 个条目吗？\n\n游戏文件不会被删除。", "履歴から {0} 件のエントリを削除しますか？\n\nゲームのファイルは削除されません。" } },
            { "log_hist_sem_arq", new[] { "[INFO] Nenhum arquivo dos mods selecionados está na pasta do jogo.", "[INFO] None of the selected mods' files are in the game folder.", "[INFO] Ningún archivo de los mods seleccionados está en la carpeta del juego.", "[ИНФО] В папке игры нет файлов выбранных модов.", "[信息] 所选模组的文件均不在游戏文件夹中。", "[情報] 選択したMODのファイルはゲームフォルダにありません。" } },
            { "log_hist_removendo", new[] { "[HISTÓRICO] Removendo {0} mod(s): {1}", "[HISTORY] Removing {0} mod(s): {1}", "[HISTORIAL] Eliminando {0} mod(s): {1}", "[ИСТОРИЯ] Удаление модов ({0}): {1}", "[历史] 正在移除 {0} 个模组：{1}", "[履歴] {0} 個のMODを削除中: {1}" } },
            { "log_hist_erro", new[] { "[AVISO] Não foi possível salvar o histórico: {0}", "[WARNING] Could not save the history: {0}", "[AVISO] No se pudo guardar el historial: {0}", "[ВНИМАНИЕ] Не удалось сохранить историю: {0}", "[警告] 无法保存历史记录：{0}", "[警告] 履歴を保存できませんでした: {0}" } },
            { "btn_limpar_sel", new[] { "LIMPAR", "CLEAR", "LIMPIAR", "СБРОС", "清除", "クリア" } },
            { "log_sel_add", new[] { "[SELEÇÃO] Adicionado: {0}  (total: {1})", "[SELECTION] Added: {0}  (total: {1})", "[SELECCIÓN] Añadido: {0}  (total: {1})", "[ВЫБОР] Добавлено: {0}  (всего: {1})", "[选择] 已添加：{0}  （共 {1} 个）", "[選択] 追加しました: {0}  （合計: {1}）" } },
            { "log_sel_limpa", new[] { "Lista limpa. Selecione um mod para começar de novo.", "List cleared. Select a mod to start again.", "Lista borrada. Seleccione un mod para empezar de nuevo.", "Список очищен. Выберите мод, чтобы начать заново.", "列表已清空。请选择模组重新开始。", "リストをクリアしました。MODを選択してやり直してください。" } },
            { "log_pacote_zero", new[] { "{0}: nenhum arquivo encontrado no jogo. O mod não está instalado ou foi instalado com outro nome.", "{0}: no files found in the game. The mod is not installed, or it was installed under a different name.", "{0}: no se encontró ningún archivo en el juego. El mod no está instalado o se instaló con otro nombre.", "{0}: в игре не найдено ни одного файла. Мод не установлен или установлен под другим именем.", "{0}：游戏中未找到任何文件。该模组未安装，或以其他名称安装。", "{0}: ゲーム内にファイルが見つかりません。MODが未導入か、別の名前で導入されています。" } },
            { "log_alvos_total", new[] { "Pronto para remover: {0} arquivo(s) de {1} mod(s). Clique em REMOVER MOD.", "Ready to remove: {0} file(s) from {1} mod(s). Click REMOVE MOD.", "Listo para eliminar: {0} archivo(s) de {1} mod(s). Haga clic en ELIMINAR MOD.", "Готово к удалению: файлов — {0}, модов — {1}. Нажмите «УДАЛИТЬ МОД».", "可以移除：{1} 个模组共 {0} 个文件。请点击“移除模组”。", "削除の準備ができました: {1} 個のMODの {0} 個のファイル。「MODを削除」を押してください。" } },
            { "msg_conf_rem_n", new[] { "Remover {0} arquivo(s) de {1} mod(s) do jogo?\n\nUm backup será criado automaticamente antes da exclusão.", "Remove {0} file(s) from {1} mod(s) in the game?\n\nA backup will be created automatically before deletion.", "¿Eliminar {0} archivo(s) de {1} mod(s) del juego?\n\nSe creará una copia de seguridad automática antes de borrar.", "Удалить файлов: {0} (модов: {1}) из игры?\n\nПеред удалением автоматически будет создана резервная копия.", "要从游戏中移除 {1} 个模组的 {0} 个文件吗？\n\n删除前将自动创建备份。", "ゲームから {1} 個のMODの {0} 個のファイルを削除しますか？\n\n削除前に自動的にバックアップが作成されます。" } },
            { "msg_conf_sim_n", new[] { "Simular a remoção de {0} arquivo(s) de {1} mod(s)?", "Simulate the removal of {0} file(s) from {1} mod(s)?", "¿Simular la eliminación de {0} archivo(s) de {1} mod(s)?", "Симулировать удаление файлов: {0} (модов: {1})?", "要模拟移除 {1} 个模组的 {0} 个文件吗？", "{1} 個のMODの {0} 個のファイルの削除をシミュレーションしますか？" } },
            { "btn_bk_total", new[] { "Backup Total (limpar jogo de mods)", "Full Backup (clean game of mods)", "Copia Total (limpiar el juego de mods)", "Полный бэкап (очистить игру от модов)", "完整备份（清除游戏中的所有模组）", "フルバックアップ（MODを全て退避）" } },
            { "btn_rest_total", new[] { "Restaurar Backup Total", "Restore Full Backup", "Restaurar Copia Total", "Восстановить полный бэкап", "恢复完整备份", "フルバックアップを復元" } },
            { "log_bk_total_ini", new[] { "BACKUP TOTAL: procurando mods instalados...", "FULL BACKUP: looking for installed mods...", "COPIA TOTAL: buscando mods instalados...", "ПОЛНЫЙ БЭКАП: поиск установленных модов...", "完整备份：正在查找已安装的模组...", "フルバックアップ: インストール済みMODを検索中..." } },
            { "log_bk_total_nada", new[] { "[INFO] Nenhum arquivo de mod encontrado nas pastas conhecidas. O jogo já está limpo.", "[INFO] No mod files found in the known folders. The game is already clean.", "[INFO] No se encontraron archivos de mods en las carpetas conocidas. El juego ya está limpio.", "[ИНФО] В известных папках файлов модов не найдено. Игра уже чистая.", "[信息] 在已知文件夹中未找到模组文件。游戏已是干净状态。", "[情報] 既知のフォルダにMODファイルは見つかりませんでした。ゲームは既にクリーンです。" } },
            { "msg_conf_bk_total", new[] { "Mover {0} arquivo(s) de mods ({1}) para um backup total e deixar o jogo SEM mods?\n\nOs arquivos serão MOVIDOS (não apagados) para:\n{2}\n\nLocais encontrados:\n{3}\n\nVocê poderá devolvê-los depois com 'Restaurar Backup Total'.", "Move {0} mod file(s) ({1}) to a full backup and leave the game WITHOUT mods?\n\nThe files will be MOVED (not deleted) to:\n{2}\n\nLocations found:\n{3}\n\nYou can put them back later with 'Restore Full Backup'.", "¿Mover {0} archivo(s) de mods ({1}) a una copia total y dejar el juego SIN mods?\n\nLos archivos se MOVERÁN (no se borrarán) a:\n{2}\n\nUbicaciones encontradas:\n{3}\n\nPodrá devolverlos después con 'Restaurar Copia Total'.", "Переместить файлы модов ({0}, {1}) в полный бэкап и оставить игру БЕЗ модов?\n\nФайлы будут ПЕРЕМЕЩЕНЫ (не удалены) в:\n{2}\n\nНайденные расположения:\n{3}\n\nПозже их можно вернуть кнопкой «Восстановить полный бэкап».", "要将 {0} 个模组文件（{1}）移动到完整备份，并让游戏不含任何模组吗？\n\n文件将被移动（而非删除）到：\n{2}\n\n找到的位置：\n{3}\n\n之后可通过“恢复完整备份”放回。", "{0} 個のMODファイル（{1}）をフルバックアップへ移動し、ゲームからMODを全て取り除きますか？\n\nファイルは削除されず、次の場所へ移動されます:\n{2}\n\n見つかった場所:\n{3}\n\n後で「フルバックアップを復元」で戻せます。" } },
            { "log_bk_total_cat", new[] { "[PASTA] {0}: {1} arquivo(s) ({2})", "[FOLDER] {0}: {1} file(s) ({2})", "[CARPETA] {0}: {1} archivo(s) ({2})", "[ПАПКА] {0}: файлов — {1} ({2})", "[文件夹] {0}：{1} 个文件（{2}）", "[フォルダ] {0}: {1} 個のファイル（{2}）" } },
            { "log_movido_total", new[] { "[MOVIDO PARA O BACKUP TOTAL] -> {0}", "[MOVED TO FULL BACKUP] -> {0}", "[MOVIDO A LA COPIA TOTAL] -> {0}", "[ПЕРЕМЕЩЕНО В ПОЛНЫЙ БЭКАП] -> {0}", "[已移入完整备份] -> {0}", "[フルバックアップへ移動] -> {0}" } },
            { "log_seria_mover", new[] { "[SERIA MOVIDO] -> {0}", "[WOULD MOVE] -> {0}", "[SE MOVERÍA] -> {0}", "[БЫЛО БЫ ПЕРЕМЕЩЕНО] -> {0}", "[将被移动] -> {0}", "[移動予定] -> {0}" } },
            { "log_bk_total_ok", new[] { "JOGO LIMPO DE MODS: {0} arquivo(s) movidos para o backup total ({1}).", "GAME CLEAN OF MODS: {0} file(s) moved to the full backup ({1}).", "JUEGO LIMPIO DE MODS: {0} archivo(s) movidos a la copia total ({1}).", "ИГРА ОЧИЩЕНА ОТ МОДОВ: файлов перемещено в полный бэкап — {0} ({1}).", "游戏已清除所有模组：已将 {0} 个文件移入完整备份（{1}）。", "MODを全て取り除きました: {0} 個のファイルをフルバックアップへ移動（{1}）。" } },
            { "log_bk_total_parcial", new[] { "BACKUP TOTAL INCOMPLETO: {0} arquivo(s) falharam e continuam no jogo.", "FULL BACKUP INCOMPLETE: {0} file(s) failed and are still in the game.", "COPIA TOTAL INCOMPLETA: {0} archivo(s) fallaron y siguen en el juego.", "ПОЛНЫЙ БЭКАП НЕ ЗАВЕРШЁН: не удалось переместить файлов — {0}, они остались в игре.", "完整备份未完成：{0} 个文件失败，仍留在游戏中。", "フルバックアップ未完了: {0} 個のファイルが失敗し、ゲームに残っています。" } },
            { "log_bk_total_sim", new[] { "[SIMULAÇÃO] {0} arquivo(s) ({1}) seriam movidos. Nada foi alterado.", "[SIMULATION] {0} file(s) ({1}) would be moved. Nothing was changed.", "[SIMULACIÓN] Se moverían {0} archivo(s) ({1}). No se modificó nada.", "[СИМУЛЯЦИЯ] Было бы перемещено файлов: {0} ({1}). Ничего не изменено.", "[模拟] 将移动 {0} 个文件（{1}）。未更改任何内容。", "[シミュレーション] {0} 個のファイル（{1}）が移動されます。何も変更されていません。" } },
            { "st_bk_total", new[] { "Movendo {0}/{1} -> {2}", "Moving {0}/{1} -> {2}", "Moviendo {0}/{1} -> {2}", "Перемещение {0}/{1} -> {2}", "正在移动 {0}/{1} -> {2}", "移動中 {0}/{1} -> {2}" } },
            { "bt_titulo", new[] { "BACKUPS TOTAIS", "FULL BACKUPS", "COPIAS TOTALES", "ПОЛНЫЕ БЭКАПЫ", "完整备份", "フルバックアップ" } },
            { "bt_restaurar", new[] { "RESTAURAR SELECIONADO", "RESTORE SELECTED", "RESTAURAR SELECCIONADO", "ВОССТАНОВИТЬ ВЫБРАННЫЙ", "恢复所选", "選択を復元" } },
            { "bt_dica", new[] { "Escolha o backup total (data e hora em que o jogo foi limpo de mods). Os arquivos voltam aos lugares originais.", "Choose the full backup (date and time the game was cleaned of mods). Files go back to their original places.", "Elija la copia total (fecha y hora en que se limpió el juego de mods). Los archivos vuelven a su lugar original.", "Выберите полный бэкап (дата и время очистки игры от модов). Файлы вернутся на прежние места.", "请选择完整备份（游戏被清除模组的日期和时间）。文件将回到原来的位置。", "フルバックアップ（MODを取り除いた日時）を選択してください。ファイルは元の場所に戻ります。" } },
            { "bt_linha", new[] { "{0} arquivo(s)  ·  {1}", "{0} file(s)  ·  {1}", "{0} archivo(s)  ·  {1}", "файлов: {0}  ·  {1}", "{0} 个文件  ·  {1}", "{0} 個のファイル  ·  {1}" } },
            { "log_sem_totais", new[] { "[INFO] Nenhum backup total encontrado.", "[INFO] No full backups found.", "[INFO] No se encontraron copias totales.", "[ИНФО] Полные бэкапы не найдены.", "[信息] 未找到完整备份。", "[情報] フルバックアップが見つかりません。" } },
            { "msg_conf_rest_total", new[] { "Restaurar {0} arquivo(s) do backup total '{1}' para o jogo?", "Restore {0} file(s) from full backup '{1}' to the game?", "¿Restaurar {0} archivo(s) de la copia total '{1}' al juego?", "Восстановить файлов: {0} из полного бэкапа '{1}' в игру?", "要将完整备份 '{1}' 中的 {0} 个文件恢复到游戏吗？", "フルバックアップ '{1}' の {0} 個のファイルをゲームに復元しますか？" } },
            { "msg_rest_total_exist", new[] { "{0} de {1} arquivo(s) do backup '{2}' já existem no jogo.\n\nSim = substituir pelos do backup\nNão = manter os do jogo e restaurar só os que faltam\nCancelar = não restaurar nada", "{0} of {1} file(s) from backup '{2}' already exist in the game.\n\nYes = replace with the backup's files\nNo = keep the game's files and restore only the missing ones\nCancel = restore nothing", "{0} de {1} archivo(s) de la copia '{2}' ya existen en el juego.\n\nSí = reemplazar por los de la copia\nNo = conservar los del juego y restaurar solo los que faltan\nCancelar = no restaurar nada", "{0} из {1} файлов бэкапа '{2}' уже есть в игре.\n\nДа = заменить файлами из бэкапа\nНет = оставить файлы игры и восстановить только отсутствующие\nОтмена = ничего не восстанавливать", "备份 '{2}' 中的 {1} 个文件里有 {0} 个已存在于游戏中。\n\n是 = 用备份中的文件替换\n否 = 保留游戏中的文件，仅恢复缺失的文件\n取消 = 不恢复任何内容", "バックアップ '{2}' の {1} 個のうち {0} 個は既にゲームに存在します。\n\nはい = バックアップのファイルで置き換える\nいいえ = ゲーム側を残し、不足分のみ復元する\nキャンセル = 何も復元しない" } },
            { "log_ignorado_existe", new[] { "[IGNORADO] já existe no jogo -> {0}", "[SKIPPED] already in the game -> {0}", "[OMITIDO] ya existe en el juego -> {0}", "[ПРОПУЩЕНО] уже есть в игре -> {0}", "[已跳过] 游戏中已存在 -> {0}", "[スキップ] 既にゲームに存在 -> {0}" } },
            { "log_rest_total_ok", new[] { "MODS RESTAURADOS: {0} arquivo(s) voltaram para o jogo. Backup total removido.", "MODS RESTORED: {0} file(s) are back in the game. Full backup removed.", "MODS RESTAURADOS: {0} archivo(s) volvieron al juego. Copia total eliminada.", "МОДЫ ВОССТАНОВЛЕНЫ: файлов возвращено в игру — {0}. Полный бэкап удалён.", "模组已恢复：{0} 个文件已回到游戏中。完整备份已删除。", "MODを復元しました: {0} 個のファイルがゲームに戻りました。フルバックアップは削除されました。" } },
            { "log_rest_total_parcial", new[] { "Restauração parcial: {0} arquivo(s) não foram restaurados. O backup foi MANTIDO em: {1}", "Partial restore: {0} file(s) were not restored. The backup was KEPT at: {1}", "Restauración parcial: {0} archivo(s) no se restauraron. La copia se CONSERVÓ en: {1}", "Частичное восстановление: не восстановлено файлов — {0}. Бэкап СОХРАНЁН в: {1}", "部分恢复：{0} 个文件未恢复。备份已保留在：{1}", "一部のみ復元: {0} 個のファイルは復元されませんでした。バックアップは次の場所に保持されています: {1}" } },
            { "log_rest_total_aviso", new[] { "[AVISO] Se o jogo foi atualizado, alguns mods podem não funcionar até serem atualizados também.", "[WARNING] If the game was updated, some mods may not work until they are updated too.", "[AVISO] Si el juego se actualizó, algunos mods pueden no funcionar hasta que también se actualicen.", "[ВНИМАНИЕ] Если игра была обновлена, некоторые моды могут не работать, пока их тоже не обновят.", "[警告] 如果游戏已更新，部分模组在更新之前可能无法使用。", "[警告] ゲームが更新された場合、一部のMODは更新されるまで動作しない可能性があります。" } },
            { "log_hist_devolvido", new[] { "[HISTÓRICO] {0} mod(s) devolvido(s) ao histórico.", "[HISTORY] {0} mod(s) put back in the history.", "[HISTORIAL] {0} mod(s) devuelto(s) al historial.", "[ИСТОРИЯ] Модов возвращено в историю: {0}.", "[历史] 已将 {0} 个模组恢复到历史记录。", "[履歴] {0} 個のMODを履歴に戻しました。" } },
            { "msg_aviso_total", new[] { "ATENÇÃO: entre os backups há {0} backup(s) TOTAL com os seus mods guardados. Excluir apagará esses mods para sempre.\n\n", "WARNING: among the backups there are {0} FULL backup(s) holding your mods. Deleting will erase those mods permanently.\n\n", "ATENCIÓN: entre las copias hay {0} copia(s) TOTAL con sus mods guardados. Eliminar borrará esos mods para siempre.\n\n", "ВНИМАНИЕ: среди бэкапов есть полные бэкапы ({0}) с вашими модами. Удаление сотрёт эти моды навсегда.\n\n", "注意：备份中有 {0} 个完整备份，保存着您的模组。删除将永久清除这些模组。\n\n", "注意: バックアップの中に、MODを保管したフルバックアップが {0} 個あります。削除するとそれらのMODは完全に失われます。\n\n" } },
            { "log_docs_ignorados", new[] { "{0}: {1} arquivo(s) fora das pastas de mod ignorado(s)", "{0}: {1} file(s) outside the mod folders ignored", "{0}: {1} archivo(s) fuera de las carpetas de mod ignorado(s)", "{0}: пропущено файлов вне папок мода — {1}", "{0}：已忽略 {1} 个位于模组文件夹之外的文件", "{0}: MODフォルダ外のファイルを {1} 個無視しました" } },
            { "rs_titulo", new[] { "RESTAURAR DO BACKUP", "RESTORE FROM BACKUP", "RESTAURAR DESDE COPIA", "ВОССТАНОВЛЕНИЕ ИЗ БЭКАПА", "从备份恢复", "バックアップから復元" } },
            { "rs_backups", new[] { "BACKUPS", "BACKUPS", "COPIAS", "БЭКАПЫ", "备份", "バックアップ" } },
            { "rs_mods", new[] { "MODS DO BACKUP", "MODS IN BACKUP", "MODS DE LA COPIA", "МОДЫ В БЭКАПЕ", "备份中的模组", "バックアップ内のMOD" } },
            { "rs_restaurar", new[] { "RESTAURAR SELECIONADOS", "RESTORE SELECTED", "RESTAURAR SELECCIONADOS", "ВОССТАНОВИТЬ ВЫБРАННЫЕ", "恢复所选", "選択を復元" } },
            { "rs_tudo", new[] { "SELECIONAR TUDO", "SELECT ALL", "SELECCIONAR TODO", "ВЫБРАТЬ ВСЕ", "全选", "すべて選択" } },
            { "rs_dica", new[] { "Escolha um backup à esquerda e, à direita, os mods que quer devolver ao jogo (Ctrl+clique para vários). Restaure primeiro os frameworks (RED4ext, Cyber Engine Tweaks...) que os outros mods exigem.", "Pick a backup on the left and, on the right, the mods you want to put back in the game (Ctrl+click for several). Restore the frameworks (RED4ext, Cyber Engine Tweaks...) first, since other mods depend on them.", "Elija una copia a la izquierda y, a la derecha, los mods que quiere devolver al juego (Ctrl+clic para varios). Restaure primero los frameworks (RED4ext, Cyber Engine Tweaks...) que exigen los demás mods.", "Выберите бэкап слева, а справа — моды, которые нужно вернуть в игру (Ctrl+щелчок для нескольких). Сначала восстановите фреймворки (RED4ext, Cyber Engine Tweaks...), которые нужны другим модам.", "在左侧选择备份，在右侧选择要放回游戏的模组（按住 Ctrl 点击可多选）。请先恢复其他模组所依赖的框架（RED4ext、Cyber Engine Tweaks 等）。", "左でバックアップを、右でゲームに戻すMODを選んでください（Ctrlクリックで複数選択）。他のMODが必要とするフレームワーク（RED4ext、Cyber Engine Tweaksなど）を先に復元してください。" } },
            { "rs_tipo_total", new[] { "TOTAL", "FULL", "TOTAL", "ПОЛНЫЙ", "完整", "フル" } },
            { "rs_tipo_rem", new[] { "REMOÇÃO", "REMOVAL", "ELIMINACIÓN", "УДАЛЕНИЕ", "移除", "削除" } },
            { "rs_info_bk", new[] { "{0} mod(s)  ·  {1} arquivo(s)  ·  {2}", "{0} mod(s)  ·  {1} file(s)  ·  {2}", "{0} mod(s)  ·  {1} archivo(s)  ·  {2}", "модов: {0}  ·  файлов: {1}  ·  {2}", "{0} 个模组  ·  {1} 个文件  ·  {2}", "{0} 個のMOD  ·  {1} 個のファイル  ·  {2}" } },
            { "msg_conf_rest_mods", new[] { "Restaurar {0} arquivo(s) de {1} mod(s) do backup '{2}' para o jogo?", "Restore {0} file(s) from {1} mod(s) in backup '{2}' to the game?", "¿Restaurar {0} archivo(s) de {1} mod(s) de la copia '{2}' al juego?", "Восстановить файлов: {0} (модов: {1}) из бэкапа '{2}' в игру?", "要将备份 '{2}' 中 {1} 个模组的 {0} 个文件恢复到游戏吗？", "バックアップ '{2}' の {1} 個のMODの {0} 個のファイルをゲームに復元しますか？" } },
            { "log_rest_mods_ok", new[] { "MODS RESTAURADOS: {0} arquivo(s) de {1} mod(s) voltaram para o jogo.", "MODS RESTORED: {0} file(s) from {1} mod(s) are back in the game.", "MODS RESTAURADOS: {0} archivo(s) de {1} mod(s) volvieron al juego.", "МОДЫ ВОССТАНОВЛЕНЫ: в игру возвращено файлов — {0} (модов: {1}).", "模组已恢复：{1} 个模组的 {0} 个文件已回到游戏中。", "MODを復元しました: {1} 個のMODの {0} 個のファイルがゲームに戻りました。" } },
            { "log_bk_restante", new[] { "O backup continua com {0} arquivo(s) de outros mods: {1}", "The backup still holds {0} file(s) from other mods: {1}", "La copia aún tiene {0} archivo(s) de otros mods: {1}", "В бэкапе остались файлы других модов ({0}): {1}", "备份中仍有其他模组的 {0} 个文件：{1}", "バックアップには他のMODの {0} 個のファイルが残っています: {1}" } },
            { "rs_sem_mod", new[] { "(sem mod)", "(no mod)", "(sin mod)", "(без мода)", "(无模组)", "(MODなし)" } },
            { "rs_antigo", new[] { "(backup antigo)", "(old backup)", "(copia antigua)", "(старый бэкап)", "(旧备份)", "(旧バックアップ)" } },
            { "log_jogo_outra", new[] { "[OUTRA INSTALAÇÃO] -> {0}  (use PROCURAR... para escolher esta)", "[OTHER INSTALL] -> {0}  (use BROWSE... to pick this one)", "[OTRA INSTALACIÓN] -> {0}  (use EXPLORAR... para elegir esta)", "[ДРУГАЯ УСТАНОВКА] -> {0}  (нажмите ОБЗОР..., чтобы выбрать её)", "[另一处安装] -> {0}  （使用“浏览...”可选择此处）", "[別のインストール] -> {0}  （「参照...」で選択できます）" } },
            { "log_ver_linha", new[] { "{0} - {1}/{2} arquivos instalados", "{0} - {1}/{2} files installed", "{0} - {1}/{2} archivos instalados", "{0} - установлено файлов: {1}/{2}", "{0} - 已安装 {1}/{2} 个文件", "{0} - {1}/{2} 個のファイルがインストール済み" } },
            { "log_dica_uso", new[] { "Como usar: selecione o arquivo do mod (.zip, .rar ou .7z) e clique em Verificar ou em REMOVER MOD.", "How to use: select the mod file (.zip, .rar or .7z), then click Check or REMOVE MOD.", "Cómo usar: seleccione el archivo del mod (.zip, .rar o .7z) y haga clic en Verificar o en ELIMINAR MOD.", "Как пользоваться: выберите файл мода (.zip, .rar или .7z) и нажмите «Проверить» или «УДАЛИТЬ МОД».", "使用方法：选择模组文件（.zip、.rar 或 .7z），然后点击“检查”或“移除模组”。", "使い方: MODファイル（.zip、.rar、.7z）を選択し、「確認」または「MODを削除」を押してください。" } },
            { "log_ver_nao", new[] { "{0} - desinstalado (0/{1} arquivos)", "{0} - not installed (0/{1} files)", "{0} - desinstalado (0/{1} archivos)", "{0} - не установлен (0/{1} файлов)", "{0} - 未安装（0/{1} 个文件）", "{0} - 未インストール（0/{1} 個のファイル）" } },
            { "log_ver_parcial", new[] { "{0} - instalado em parte ({1}/{2} arquivos)", "{0} - partly installed ({1}/{2} files)", "{0} - instalado en parte ({1}/{2} archivos)", "{0} - установлен частично ({1}/{2} файлов)", "{0} - 部分安装（{1}/{2} 个文件）", "{0} - 一部のみインストール（{1}/{2} 個のファイル）" } },
            { "log_mod_removido", new[] { "{0} - removido ({1} arquivo(s))", "{0} - removed ({1} file(s))", "{0} - eliminado ({1} archivo(s))", "{0} - удалён (файлов: {1})", "{0} - 已移除（{1} 个文件）", "{0} - 削除しました（{1} 個のファイル）" } },
            { "log_mod_removido_parcial", new[] { "{0} - removido em parte ({1} de {2} arquivo(s))", "{0} - partly removed ({1} of {2} file(s))", "{0} - eliminado en parte ({1} de {2} archivo(s))", "{0} - удалён частично ({1} из {2} файлов)", "{0} - 部分移除（{2} 个文件中的 {1} 个）", "{0} - 一部のみ削除（{2} 個中 {1} 個）" } },
            { "log_rem_final", new[] { "Concluído: {0} mod(s) removido(s) ({1} arquivo(s)).", "Done: {0} mod(s) removed ({1} file(s)).", "Completado: {0} mod(s) eliminado(s) ({1} archivo(s)).", "Готово: удалено модов — {0} (файлов: {1}).", "完成：已移除 {0} 个模组（{1} 个文件）。", "完了: {0} 個のMODを削除しました（{1} 個のファイル）。" } },
            { "log_rem_final_falhas", new[] { "Concluído com problemas: {0} arquivo(s) removido(s) e {1} com falha (veja as linhas em rosa acima).", "Finished with problems: {0} file(s) removed and {1} failed (see the pink lines above).", "Completado con problemas: {0} archivo(s) eliminado(s) y {1} con fallo (vea las líneas rosas arriba).", "Завершено с проблемами: удалено файлов — {0}, сбоев — {1} (см. розовые строки выше).", "完成但有问题：已移除 {0} 个文件，{1} 个失败（见上方粉色行）。", "問題ありで完了: {0} 個を削除、{1} 個が失敗（上のピンク色の行を参照）。" } },
            { "log_rem_backup", new[] { "Backup salvo em: {0}", "Backup saved at: {0}", "Copia de seguridad guardada en: {0}", "Резервная копия сохранена в: {0}", "备份已保存到：{0}", "バックアップの保存先: {0}" } },
            { "log_rem_desfazer", new[] { "Para desfazer, clique em Restaurar do Backup.", "To undo, click Restore from Backup.", "Para deshacer, haga clic en Restaurar desde Copia.", "Чтобы отменить, нажмите «Восстановить из бэкапа».", "如需撤销，请点击“从备份恢复”。", "元に戻すには「バックアップから復元」を押してください。" } },
            { "log_sim_final", new[] { "Simulação concluída, nada foi alterado: {0} mod(s) e {1} arquivo(s) seriam removidos.", "Simulation finished, nothing was changed: {0} mod(s) and {1} file(s) would be removed.", "Simulación completada, no se modificó nada: se eliminarían {0} mod(s) y {1} archivo(s).", "Симуляция завершена, ничего не изменено: было бы удалено модов — {0}, файлов — {1}.", "模拟完成，未更改任何内容：将移除 {0} 个模组、{1} 个文件。", "シミュレーション完了、何も変更されていません: {0} 個のMODと {1} 個のファイルが削除されます。" } },
            { "btn_sobre", new[] { "SOBRE", "ABOUT", "ACERCA DE", "О ПРОГРАММЕ", "关于", "情報" } },
            { "sb_titulo", new[] { "Sobre o UnMod 2077", "About UnMod 2077", "Acerca de UnMod 2077", "О программе UnMod 2077", "关于 UnMod 2077", "UnMod 2077 について" } },
            { "sb_versao", new[] { "Versão {0}", "Version {0}", "Versión {0}", "Версия {0}", "版本 {0}", "バージョン {0}" } },
            { "sb_desc", new[] { "Remove mods do Cyberpunk 2077 usando o arquivo original do mod (.zip, .rar ou .7z), com backup automático, restauração por mod e backup total.", "Removes Cyberpunk 2077 mods using the original mod file (.zip, .rar or .7z), with automatic backup, per-mod restore and a full backup.", "Elimina mods de Cyberpunk 2077 usando el archivo original del mod (.zip, .rar o .7z), con copia de seguridad automática, restauración por mod y copia total.", "Удаляет моды Cyberpunk 2077 по исходному файлу мода (.zip, .rar или .7z) с автоматическим бэкапом, восстановлением по модам и полным бэкапом.", "使用模组的原始文件（.zip、.rar 或 .7z）移除 Cyberpunk 2077 模组，支持自动备份、按模组恢复和完整备份。", "MODの元のファイル（.zip、.rar、.7z）を使ってCyberpunk 2077のMODを削除します。自動バックアップ、MOD単位の復元、フルバックアップに対応。" } },
            { "sb_creditos", new[] { "Criado por BatMany (ideia, direção do projeto, testes e publicação).\nCódigo, traduções e textos escritos com ajuda de IA (Claude, da Anthropic). As traduções não foram revisadas por falantes nativos.\nInspirado no projeto de código aberto CyberpunkZip-Archive-Mod-Remover.", "Created by BatMany (idea, project direction, testing and release).\nCode, translations and texts written with AI assistance (Claude, by Anthropic). Translations have not been reviewed by native speakers.\nInspired by the open-source project CyberpunkZip-Archive-Mod-Remover.", "Creado por BatMany (idea, dirección del proyecto, pruebas y publicación).\nCódigo, traducciones y textos escritos con ayuda de IA (Claude, de Anthropic). Las traducciones no han sido revisadas por hablantes nativos.\nInspirado en el proyecto de código abierto CyberpunkZip-Archive-Mod-Remover.", "Автор: BatMany (идея, руководство проектом, тестирование и публикация).\nКод, переводы и тексты написаны с помощью ИИ (Claude, Anthropic). Переводы не проверялись носителями языка.\nВдохновлено проектом с открытым кодом CyberpunkZip-Archive-Mod-Remover.", "作者：BatMany（创意、项目方向、测试与发布）。\n代码、翻译和文本在 AI（Anthropic 的 Claude）协助下编写。翻译未经母语者审校。\n灵感来自开源项目 CyberpunkZip-Archive-Mod-Remover。", "作者: BatMany（アイデア、プロジェクトの方向性、テスト、公開）。\nコード、翻訳、文章はAI（AnthropicのClaude）の支援で作成されました。翻訳はネイティブスピーカーによる確認を受けていません。\nオープンソースプロジェクト CyberpunkZip-Archive-Mod-Remover に着想を得ています。" } },
            { "sb_terceiros", new[] { "Usa SharpCompress (Adam Hathcock, licença MIT) para ler .zip, .rar e .7z, e o .NET da Microsoft.", "Uses SharpCompress (Adam Hathcock, MIT license) to read .zip, .rar and .7z files, and Microsoft .NET.", "Usa SharpCompress (Adam Hathcock, licencia MIT) para leer .zip, .rar y .7z, y .NET de Microsoft.", "Использует SharpCompress (Adam Hathcock, лицензия MIT) для чтения .zip, .rar и .7z, а также .NET от Microsoft.", "使用 SharpCompress（Adam Hathcock，MIT 许可证）读取 .zip、.rar 和 .7z，以及微软 .NET。", "SharpCompress（Adam Hathcock、MITライセンス）で.zip、.rar、.7zを読み取り、Microsoft .NETを使用しています。" } },
            { "sb_aviso", new[] { "Ferramenta não oficial, feita por fã, sem vínculo com a CD PROJEKT RED. Cyberpunk 2077 é marca da CD PROJEKT S.A.\nEste programa não faz conexões de rede e não coleta dados. Use por sua conta e risco.", "Unofficial fan-made tool, not affiliated with CD PROJEKT RED. Cyberpunk 2077 is a trademark of CD PROJEKT S.A.\nThis program makes no network connections and collects no data. Use at your own risk.", "Herramienta no oficial hecha por un fan, sin vínculo con CD PROJEKT RED. Cyberpunk 2077 es marca de CD PROJEKT S.A.\nEste programa no realiza conexiones de red ni recopila datos. Úselo bajo su propia responsabilidad.", "Неофициальный фанатский инструмент, не связанный с CD PROJEKT RED. Cyberpunk 2077 — товарный знак CD PROJEKT S.A.\nПрограмма не устанавливает сетевых соединений и не собирает данные. Используйте на свой страх и риск.", "非官方的粉丝制作工具，与 CD PROJEKT RED 无关。Cyberpunk 2077 是 CD PROJEKT S.A. 的商标。\n本程序不进行网络连接，也不收集数据。使用风险自负。", "ファン制作の非公式ツールで、CD PROJEKT REDとは関係ありません。Cyberpunk 2077はCD PROJEKT S.A.の商標です。\nこのプログラムはネットワーク接続を行わず、データも収集しません。自己責任でご利用ください。" } },
            { "sb_dados", new[] { "Dados do programa: {0}", "Program data: {0}", "Datos del programa: {0}", "Данные программы: {0}", "程序数据：{0}", "プログラムのデータ: {0}" } },
            { "btn_verif_steam", new[] { "Verificar Arquivos (Steam)", "Verify Game Files (Steam)", "Verificar Archivos (Steam)", "Проверить файлы игры (Steam)", "验证游戏文件（Steam）", "ゲームファイルを検証（Steam）" } },
            { "msg_verif_steam", new[] { "Isso abre a Steam e verifica os arquivos do Cyberpunk 2077, baixando de novo qualquer arquivo ORIGINAL do jogo que esteja faltando ou alterado.\n\nSeus mods não são apagados, mas se um mod alterou um arquivo original, esse arquivo volta ao normal e o mod pode parar de funcionar.\n\nContinuar?", "This opens Steam and verifies the Cyberpunk 2077 files, downloading again any ORIGINAL game file that is missing or modified.\n\nYour mods are not deleted, but if a mod changed an original file, that file goes back to normal and the mod may stop working.\n\nContinue?", "Esto abre Steam y verifica los archivos de Cyberpunk 2077, descargando de nuevo cualquier archivo ORIGINAL del juego que falte o esté modificado.\n\nSus mods no se borran, pero si un mod modificó un archivo original, ese archivo vuelve a la normalidad y el mod puede dejar de funcionar.\n\n¿Continuar?", "Откроется Steam, и файлы Cyberpunk 2077 будут проверены: отсутствующие или изменённые ОРИГИНАЛЬНЫЕ файлы игры загрузятся заново.\n\nВаши моды не удаляются, но если мод изменил оригинальный файл, он вернётся к исходному виду, и мод может перестать работать.\n\nПродолжить?", "这将打开 Steam 并验证 Cyberpunk 2077 的文件，重新下载缺失或被修改的游戏原始文件。\n\n您的模组不会被删除，但如果某个模组修改了原始文件，该文件会恢复原样，模组可能因此无法使用。\n\n是否继续？", "Steamを開いてCyberpunk 2077のファイルを検証し、欠けている、または変更されたゲームの元のファイルを再ダウンロードします。\n\nMODは削除されませんが、MODが元のファイルを変更していた場合、そのファイルは元に戻り、MODが動作しなくなる可能性があります。\n\n続行しますか？" } },
            { "msg_verif_outra_loja", new[] { "O jogo não parece ser da Steam. Faça a verificação pelo launcher da sua loja:\n\n• GOG Galaxy: Gerenciar instalação > Verificar / Reparar\n• Epic Games: Biblioteca > ... ao lado do jogo > Gerenciar > Verificar", "The game does not look like a Steam install. Verify it through your store's launcher:\n\n• GOG Galaxy: Manage installation > Verify / Repair\n• Epic Games: Library > ... next to the game > Manage > Verify", "El juego no parece ser de Steam. Haga la verificación desde el launcher de su tienda:\n\n• GOG Galaxy: Administrar instalación > Verificar / Reparar\n• Epic Games: Biblioteca > ... junto al juego > Administrar > Verificar", "Похоже, игра установлена не из Steam. Проверьте файлы через лаунчер вашего магазина:\n\n• GOG Galaxy: Управление установкой > Проверить / Восстановить\n• Epic Games: Библиотека > ... рядом с игрой > Управление > Проверить", "该游戏看起来不是 Steam 版本。请通过您所用商店的启动器进行验证：\n\n• GOG Galaxy：管理安装 > 验证/修复\n• Epic Games：库 > 游戏旁的 ... > 管理 > 验证", "このゲームはSteam版ではないようです。お使いのストアのランチャーで検証してください:\n\n• GOG Galaxy: インストールの管理 > 検証/修復\n• Epic Games: ライブラリ > ゲーム横の「...」 > 管理 > 検証" } },
            { "log_verif_steam_ok", new[] { "Pedido enviado à Steam. Acompanhe a verificação na janela da Steam.", "Request sent to Steam. Follow the verification in the Steam window.", "Solicitud enviada a Steam. Siga la verificación en la ventana de Steam.", "Запрос отправлен в Steam. Следите за проверкой в окне Steam.", "已向 Steam 发出请求。请在 Steam 窗口中查看验证进度。", "Steamにリクエストを送信しました。Steamのウィンドウで検証の進行を確認してください。" } },
            { "log_err_steam", new[] { "[ERRO] Não foi possível abrir a Steam: {0}", "[ERROR] Could not open Steam: {0}", "[ERROR] No se pudo abrir Steam: {0}", "[ОШИБКА] Не удалось открыть Steam: {0}", "[错误] 无法打开 Steam：{0}", "[エラー] Steamを開けませんでした: {0}" } },
            { "log_limpeza_ok", new[] { "Backups limpos: {0} item(ns) excluído(s), {1} liberado(s).", "Backups cleared: {0} item(s) deleted, {1} freed.", "Copias eliminadas: {0} elemento(s) borrado(s), {1} liberado(s).", "Резервные копии очищены: удалено элементов — {0}, освобождено — {1}.", "备份已清理：删除 {0} 项，释放 {1}。", "バックアップを削除しました: {0} 件、{1} 解放。" } },
            { "log_iniciando", new[] { "Iniciando Cyberpunk 2077...", "Launching Cyberpunk 2077...", "Iniciando Cyberpunk 2077...", "Запуск Cyberpunk 2077...", "正在启动 Cyberpunk 2077...", "Cyberpunk 2077 を起動しています..." } },
            { "log_jogo_rodando", new[] { "[AVISO] O Cyberpunk 2077 já está em execução.", "[WARNING] Cyberpunk 2077 is already running.", "[AVISO] Cyberpunk 2077 ya se está ejecutando.", "[ВНИМАНИЕ] Cyberpunk 2077 уже запущена.", "[警告] Cyberpunk 2077 已在运行。", "[警告] Cyberpunk 2077 は既に実行中です。" } },
            { "log_err_iniciar", new[] { "[ERRO] Não foi possível iniciar o jogo: {0}", "[ERROR] Could not launch the game: {0}", "[ERROR] No se pudo iniciar el juego: {0}", "[ОШИБКА] Не удалось запустить игру: {0}", "[错误] 无法启动游戏：{0}", "[エラー] ゲームを起動できませんでした: {0}" } },
        };
    }

    /// <summary>
    /// ComboBox 100% desenhado pelo programa: o campo fechado e a lista suspensa usam as cores do tema ativo,
    /// sem a borda e o botão brancos padrão do Windows (a seta é um pequeno triângulo na cor do tema).
    /// </summary>
    internal class TemaComboBox : ComboBox
    {
        public Color CorBorda = Color.Cyan;
        public Color CorSeta = Color.Lime;
        public Color CorSelecaoFundo = Color.Cyan;
        public Color CorSelecaoTexto = Color.Black;
        private bool _hover;

        private const TextFormatFlags FlagsTexto =
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        public TemaComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            IntegralHeight = false;
            ItemHeight = 22;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
        protected override void OnDropDown(EventArgs e)
        {
            DropDownHeight = Math.Max(1, Items.Count) * ItemHeight + 2;   // lista sem barra de rolagem
            base.OnDropDown(e);
            Invalidate();
        }

        /// <summary>Campo fechado: fundo, borda, texto selecionado e seta nas cores do tema.</summary>
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            Color paiCombo = Parent != null ? Parent.BackColor : BackColor;
            using (var bPai = new SolidBrush(paiCombo)) g.FillRectangle(bPai, r);
            var modoBorda = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var caminho = Hud.Chanfro(new RectangleF(0.5f, 0.5f, r.Width - 1, r.Height - 1), 7))
            {
                using (var fundo = new SolidBrush(BackColor)) g.FillPath(fundo, caminho);
                using (var borda = new Pen((_hover || DroppedDown) ? CorSeta : CorBorda)) g.DrawPath(borda, caminho);
            }
            g.SmoothingMode = modoBorda;

            const int larguraSeta = 26;
            using (var div = new Pen(CorBorda))
                g.DrawLine(div, r.Right - larguraSeta, 4, r.Right - larguraSeta, r.Height - 5);

            int cx = r.Right - larguraSeta / 2 - 1, cy = r.Height / 2;
            var triangulo = new[] { new Point(cx - 5, cy - 2), new Point(cx + 5, cy - 2), new Point(cx, cy + 3) };
            var modo = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var seta = new SolidBrush(CorSeta)) g.FillPolygon(seta, triangulo);
            g.SmoothingMode = modo;

            string texto = SelectedIndex >= 0 ? GetItemText(Items[SelectedIndex]) : string.Empty;
            TextRenderer.DrawText(g, texto, Font, new Rectangle(7, 0, r.Width - larguraSeta - 9, r.Height), ForeColor, FlagsTexto);
        }

        /// <summary>Itens da lista suspensa: item destacado usa as cores de seleção do tema.</summary>
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selecionado = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            Color fundo = selecionado ? CorSelecaoFundo : BackColor;
            Color texto = selecionado ? CorSelecaoTexto : ForeColor;
            using (var b = new SolidBrush(fundo)) e.Graphics.FillRectangle(b, e.Bounds);
            var area = new Rectangle(e.Bounds.X + 7, e.Bounds.Y, e.Bounds.Width - 7, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, area, texto, FlagsTexto);
        }
    }

    /// <summary>Utilitários de desenho do visual HUD (cantos chanfrados e linhas finas, como nos menus do jogo).</summary>
    internal static class Hud
    {
        /// <summary>Retângulo com os cantos superior-esquerdo e inferior-direito cortados.</summary>
        public static System.Drawing.Drawing2D.GraphicsPath Chanfro(RectangleF r, float c)
        {
            var p = new System.Drawing.Drawing2D.GraphicsPath();
            p.AddPolygon(new[]
            {
                new PointF(r.Left + c, r.Top), new PointF(r.Right, r.Top),
                new PointF(r.Right, r.Bottom - c), new PointF(r.Right - c, r.Bottom),
                new PointF(r.Left, r.Bottom), new PointF(r.Left, r.Top + c)
            });
            return p;
        }

        /// <summary>Mistura duas cores (t = 0 devolve a, t = 1 devolve b).</summary>
        public static Color Misturar(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static void Suave(Graphics g) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; }
        public static void Nitido(Graphics g) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None; }
    }

    /// <summary>Cartão HUD: cantos chanfrados, borda fina, realces de destaque e título embutido.</summary>
    internal class CaixaNeon : Panel
    {
        public string Titulo = "";
        public Color CorBorda = Color.Cyan;
        public Color CorTitulo = Color.Yellow;

        public CaixaNeon()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            Hud.Suave(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Hud.Chanfro(r, 14))
            {
                using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(120, CorBorda), 1f)) g.DrawPath(pen, path);
            }
            // realces de destaque: um no topo (após o chanfro) e outro na base
            using (var pen = new Pen(CorTitulo, 3f))
            {
                g.DrawLine(pen, 15f, 1.5f, 61f, 1.5f);
                g.DrawLine(pen, Width - 15f, Height - 2.5f, Width - 61f, Height - 2.5f);
            }
            Hud.Nitido(g);

            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            using (var f = new Font(Font, FontStyle.Bold))
            {
                using (var b = new SolidBrush(CorTitulo)) g.FillRectangle(b, 16, 11, 4, 14);
                TextRenderer.DrawText(g, Titulo, f, new Point(26, 9), CorTitulo, flags);
                Size tam = TextRenderer.MeasureText(g, Titulo, f, new Size(int.MaxValue, int.MaxValue), flags);
                using (var pen = new Pen(Color.FromArgb(70, CorBorda)))
                    g.DrawLine(pen, 26 + tam.Width + 10, 18, Width - 18, 18);
            }
        }
    }

    /// <summary>Botão HUD: cantos chanfrados, borda fina na cor de destaque e animação suave ao passar o mouse.</summary>
    internal class HudButton : Button
    {
        public Color Cor = Color.Cyan;         // cor de destaque do botão
        public Color CorBase = Color.Black;    // fundo base (muda com o tema)
        public bool Solido;                    // true = estilo corporativo (tema claro): preenchido, com texto branco
        private float _anim;                   // 0 = normal, 1 = com o mouse em cima (animado)
        private bool _hover, _pressed;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 15 };

        public HudButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            _timer.Tick += (s, e) =>
            {
                float alvo = _hover ? 1f : 0f;
                _anim += (alvo - _anim) * 0.35f;
                if (Math.Abs(alvo - _anim) < 0.02f) { _anim = alvo; _timer.Stop(); }
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; _timer.Start(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; _timer.Start(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

        /// <summary>Estilo corporativo do tema claro: botão preenchido com a cor de destaque e texto branco; desativado em cinza.</summary>
        private void PintarSolido(Graphics g, Color pai)
        {
            float t = Enabled ? Math.Max(_anim, _pressed ? 1f : 0f) : 0f;
            Color cinza = Color.FromArgb(110, 118, 132);
            Color fundo, borda, texto;
            if (Enabled)
            {
                fundo = Hud.Misturar(Cor, Color.Black, 0.04f + 0.14f * t + (_pressed ? 0.10f : 0f));
                borda = Hud.Misturar(Cor, Color.Black, 0.30f);
                texto = Color.White;
            }
            else
            {
                fundo = Hud.Misturar(pai, cinza, 0.16f);
                borda = Hud.Misturar(pai, cinza, 0.30f);
                texto = Hud.Misturar(pai, cinza, 0.60f);
            }

            Hud.Suave(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Hud.Chanfro(r, 9))
            {
                using (var b = new SolidBrush(fundo)) g.FillPath(b, path);
                using (var pen = new Pen(borda, 1f)) g.DrawPath(pen, path);
            }
            // realces claros (topo e base), que se alargam com o mouse em cima
            float ext = 18f + 22f * t;
            using (var pen = new Pen(Enabled ? Color.FromArgb(190, 255, 255, 255) : borda, 2f))
            {
                g.DrawLine(pen, 9.5f, 1.5f, 9.5f + ext, 1.5f);
                g.DrawLine(pen, Width - 9.5f, Height - 2.5f, Width - 9.5f - ext, Height - 2.5f);
            }
            Hud.Nitido(g);

            var area = new Rectangle(10, 2, Math.Max(10, Width - 20), Math.Max(10, Height - 4));
            TextRenderer.DrawText(g, Text, Font, area, texto,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            if (Solido) { PintarSolido(g, pai); return; }

            Color acento = Enabled ? Cor : Hud.Misturar(CorBase, Cor, 0.30f);
            float t = Enabled ? Math.Max(_anim, _pressed ? 1f : 0f) : 0f;
            Color fundo = Hud.Misturar(CorBase, acento, 0.06f + 0.20f * t + (_pressed ? 0.12f : 0f));

            Hud.Suave(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Hud.Chanfro(r, 9))
            {
                using (var b = new SolidBrush(fundo)) g.FillPath(b, path);
                using (var pen = new Pen(acento, 1f)) g.DrawPath(pen, path);
            }
            // realces grossos (topo e base), que se alargam com o mouse em cima
            float ext = 18f + 22f * t;
            using (var pen = new Pen(acento, 2.5f))
            {
                g.DrawLine(pen, 9.5f, 1.2f, 9.5f + ext, 1.2f);
                g.DrawLine(pen, Width - 9.5f, Height - 2.2f, Width - 9.5f - ext, Height - 2.2f);
            }
            Hud.Nitido(g);

            var area = new Rectangle(10, 2, Math.Max(10, Width - 20), Math.Max(10, Height - 4));
            Color corTexto = Enabled ? acento : Hud.Misturar(CorBase, Cor, 0.45f);
            TextRenderer.DrawText(g, Text, Font, area, corTexto,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Interruptor HUD (substitui a caixa de seleção): trilho chanfrado com indicador deslizante.</summary>
    internal class HudToggle : CheckBox
    {
        public Color Cor = Color.Yellow;       // cor quando ligado
        public Color CorTrilho = Color.Gray;   // cor quando desligado
        private float _anim;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 15 };

        public HudToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Cursor = Cursors.Hand;
            _timer.Tick += (s, e) =>
            {
                float alvo = Checked ? 1f : 0f;
                _anim += (alvo - _anim) * 0.35f;
                if (Math.Abs(alvo - _anim) < 0.02f) { _anim = alvo; _timer.Stop(); }
                Invalidate();
            };
        }

        protected override void OnCheckedChanged(EventArgs e) { _timer.Start(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            const int tw = 46, th = 22;
            float y0 = (Height - th) / 2f;
            Color ativo = Enabled ? Cor : Hud.Misturar(pai, Cor, 0.35f);
            Color trilho = Enabled ? CorTrilho : Hud.Misturar(pai, CorTrilho, 0.5f);
            Color borda = Hud.Misturar(trilho, ativo, _anim);
            Color fundo = Hud.Misturar(pai, ativo, 0.04f + 0.22f * _anim);

            Hud.Suave(g);
            using (var path = Hud.Chanfro(new RectangleF(0.5f, y0 + 0.5f, tw - 1, th - 1), 6))
            {
                using (var b = new SolidBrush(fundo)) g.FillPath(b, path);
                using (var pen = new Pen(borda, 1f)) g.DrawPath(pen, path);
            }
            float tx = 4 + (tw - 8 - 14) * _anim;
            using (var path = Hud.Chanfro(new RectangleF(tx, y0 + 4, 14, th - 8), 3))
            using (var b = new SolidBrush(borda)) g.FillPath(b, path);
            Hud.Nitido(g);

            var area = new Rectangle(tw + 12, 0, Math.Max(10, Width - tw - 12), Height);
            TextRenderer.DrawText(g, Text, Font, area, Enabled ? ForeColor : Hud.Misturar(pai, ForeColor, 0.5f),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Barra de progresso HUD: trilho chanfrado preenchido com blocos segmentados.</summary>
    internal class HudProgress : Control
    {
        public Color Cor = Color.Yellow;
        public Color CorTrilho = Color.Gray;
        private int _max = 100, _val;

        public int Maximum { get { return _max; } set { _max = Math.Max(1, value); if (_val > _max) _val = _max; Invalidate(); } }
        public int Value { get { return _val; } set { _val = Math.Max(0, Math.Min(value, _max)); Invalidate(); } }

        public HudProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            Hud.Suave(g);
            using (var path = Hud.Chanfro(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 4))
            {
                using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (var pen = new Pen(CorTrilho)) g.DrawPath(pen, path);
            }
            Hud.Nitido(g);

            int largura = (int)((Width - 6) * (double)_val / _max);
            using (var b = new SolidBrush(Cor))
                for (int px = 0; px < largura; px += 10)
                    g.FillRectangle(b, 3 + px, 3, Math.Min(7, largura - px), Math.Max(1, Height - 6));
        }
    }

    /// <summary>Campo de texto HUD somente leitura (mostra caminhos com reticências no meio quando são longos).</summary>
    internal class CampoHud : Control
    {
        public Color CorBorda = Color.Cyan;
        public Color CorMarca = Color.Yellow;

        public CampoHud()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            Hud.Suave(g);
            using (var path = Hud.Chanfro(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 7))
            {
                using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(150, CorBorda))) g.DrawPath(pen, path);
            }
            Hud.Nitido(g);
            using (var b = new SolidBrush(CorMarca)) g.FillRectangle(b, 1, 9, 3, Math.Max(2, Height - 18));

            TextRenderer.DrawText(g, Text, Font, new Rectangle(12, 0, Math.Max(10, Width - 18), Height), ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix);
        }
    }
    /// <summary>Cartão lateral direito com divisórias internas estilo HUD para agrupar os botões.</summary>
    internal class PainelAcoes : Panel
    {
        public Color CorBorda = Color.Cyan;
        public Color CorDestaque = Color.Yellow;
        public readonly List<KeyValuePair<int, string>> Secoes = new List<KeyValuePair<int, string>>();

        public PainelAcoes()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color pai = Parent != null ? Parent.BackColor : BackColor;
            using (var b = new SolidBrush(pai)) g.FillRectangle(b, ClientRectangle);

            Hud.Suave(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Hud.Chanfro(r, 14))
            {
                using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(120, CorBorda), 1f)) g.DrawPath(pen, path);
            }
            using (var pen = new Pen(CorDestaque, 3f))
            {
                g.DrawLine(pen, 15f, 1.5f, 65f, 1.5f);
                g.DrawLine(pen, Width - 15f, Height - 2.5f, Width - 65f, Height - 2.5f);
            }
            Hud.Nitido(g);

            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            using (var f = new Font(Font.FontFamily, 9.5f, FontStyle.Bold))
            {
                foreach (var sec in Secoes)
                {
                    int y = sec.Key;
                    using (var b = new SolidBrush(CorDestaque)) g.FillRectangle(b, 14, y + 2, 4, 14);
                    string titulo = sec.Value + " ]";
                    TextRenderer.DrawText(g, titulo, f, new Point(24, y), CorDestaque, flags);
                    Size tam = TextRenderer.MeasureText(g, titulo, f, new Size(int.MaxValue, int.MaxValue), flags);
                    using (var pen = new Pen(Color.FromArgb(70, CorBorda)))
                        g.DrawLine(pen, 24 + tam.Width + 8, y + 9, Width - 16, y + 9);
                }
            }
        }
    }

    public class MainForm : Form
    {
        // ------------------------- Identidade -------------------------
        private const string NomeOficial = "UnMod 2077 - Mod Remover [v3.0]";
        private const string VersaoPrograma = "3.0";
        // Links da janela "Sobre": preencha quando as páginas existirem (vazio = o botão não aparece)
        private const string UrlGitHub = "https://github.com/BatManyBR/UnMod2077-ModRemover";
        private const string UrlNexus = "https://www.nexusmods.com/cyberpunk2077/mods/37781";
        private const string TextoBanner = "UNMOD 2077";
        private const string PastaBackupRaiz = "Mod_Remover_Backup";   // backups: <jogo>\Mod_Remover_Backup\<AAAAMMDD_HHMMSS>
        private const string IdSteam = "1091500";     // AppID Steam do Cyberpunk 2077
        private const string IdGog = "1423049311";  // ID GOG do Cyberpunk 2077

        // true  = janela redimensionável | false = tamanho fixo (FixedSingle, sem botão maximizar)
        private static readonly bool JanelaRedimensionavel = true;

        // Pastas "de fábrica" do jogo que nunca serão apagadas na limpeza de pastas órfãs
        private static readonly HashSet<string> PastasProtegidas =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "archive", "bin", "engine", "r6", "tools" };

        // ------------------------- Paleta (muda com o tema) -------------------------
        private static Color CorFundo = Color.FromArgb(10, 10, 15);
        private static Color CorCaixa = Color.FromArgb(14, 16, 23);
        private static Color CorPainel = Color.FromArgb(20, 22, 30);
        private static Color CorCiano = Color.FromArgb(0, 240, 255);
        private static Color CorLima = Color.FromArgb(182, 255, 0);
        private static Color CorAmarelo = Color.FromArgb(245, 233, 0);
        private static Color CorRosa = Color.FromArgb(255, 42, 109);
        private static Color CorTexto = Color.FromArgb(200, 210, 220);
        private static Color CorLog = Color.FromArgb(3, 8, 6);
        private static Color CorHover = Color.FromArgb(40, 44, 58);
        private static Color CorDestaque = Color.FromArgb(0, 240, 255);
        private static Color CorLaranja = Color.FromArgb(255, 140, 0);
        // Cores dos botões por função (no tema escuro são as mesmas cores neon; no claro, tons corporativos)
        private static Color BtnInfo = Color.FromArgb(0, 240, 255);   // ações neutras: verificar, histórico, detectar, procurar
        private static Color BtnAccent = Color.FromArgb(252, 238, 9);   // selecionar mods, backups
        private static Color BtnDanger = Color.FromArgb(255, 42, 109);  // remover, limpar
        private static Color BtnGo = Color.FromArgb(182, 255, 0);   // iniciar o jogo
        private static Color CorRotulo = Color.FromArgb(252, 238, 9);   // rótulos pequenos (ex.: IDIOMA //)
        private static Color CorBordaCard = Color.FromArgb(0, 240, 255);  // borda dos cartões
        private static bool TemaClaroAtivo;

        // ------------------------- Controles -------------------------
        private Label lblBanner, lblSubTitulo, lblSub, lblIdioma, lblStatus, lblDica, lblLegenda;
        private TemaComboBox cmbIdioma;
        private CaixaNeon boxJogo, boxMod, boxSim, boxTerminal;
        private PainelAcoes boxAcoes;
        private CampoHud txtJogo, txtZip;
        private HudButton btnDetectar, btnPasta, btnZip, btnVerificar, btnRemover, btnRestaurar, btnIniciar, btnLimparBk, btnTema, btnHistorico, btnBackupTotal, btnLimparSel, btnSobre, btnVerifSteam;
        private HudToggle chkSimulacao;
        private RichTextBox log;
        private HudProgress progresso;
        private Bitmap logo;                          // logo do cabeçalho (vem do icon.ico, se existir)

        // ------------------------- Estado -------------------------
        private bool temaEscuro = true;                  // padrão: Modo Escuro
        private bool emExecucao;
        private readonly Dictionary<string, string> donoDoArquivo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // arquivo no jogo -> nome do mod (pasta do backup)
        private int modsAlvo;                            // quantos mods selecionados têm arquivos para remover
        private List<string> zips = new List<string>();  // ZIPs selecionados (seleção múltipla)
        private List<KeyValuePair<string, string>> alvos = new List<KeyValuePair<string, string>>(); // (relativo, completo)
        private readonly List<LinhaLog> linhasLog = new List<LinhaLog>();  // histórico do terminal (recolorido ao trocar de tema)

        private class LinhaLog { public string Texto; public int Papel; public bool Negrito; }
        private class ItemMod { public string Rel; public string Instalado; }   // Rel = caminho de instalação; Instalado = caminho completo se existir
        private class ModInfo { public string Nome; public string Caminho; public int Ignorados; public List<ItemMod> Itens = new List<ItemMod>(); }

        // ------------------------- Banner (efeito digitação + glitch) -------------------------
        private const int BannerX = 102;
        private const string CaracteresGlitch = "#@$%&*!?<>[]{}/\\|01";
        private System.Windows.Forms.Timer tBanner;
        private int bannerPasso;
        private readonly Random rnd = new Random();

        // =====================================================================================
        //  CONSTRUTOR: monta toda a interface via código
        // =====================================================================================
        public MainForm()
        {
            Idiomas.Atual = Idiomas.DetectarDoSistema();   // idioma inicial = idioma do Windows

            // ---------- Janela ----------
            Text = NomeOficial;
            try { if (File.Exists("icon.ico")) { this.Icon = new Icon("icon.ico"); } } catch { }
            try { if (File.Exists("icon.ico")) logo = new Icon("icon.ico", 64, 64).ToBitmap(); } catch { }
            if (logo == null)   // sem icon.ico ao lado do .exe: usa o ícone embutido no próprio programa
            {
                var embutido = Embutidos.CarregarIcone();
                if (embutido != null) this.Icon = embutido;
                logo = Embutidos.CarregarLogo();
            }
            ClientSize = new Size(1180, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Consolas", 10f);
            AllowDrop = true;
            DragEnter += AoArrastar;
            DragDrop += AoSoltar;

            // Anti-artefatos de desenho ao redimensionar
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;

            if (JanelaRedimensionavel) MinimumSize = new Size(Size.Width, Size.Height - 110);
            else { FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; }

            // ---------- Cabeçalho: banner + subtítulo (a logo é desenhada no OnPaint) ----------
            lblBanner = new Label
            {
                AutoSize = true,
                Location = new Point(BannerX, 4),
                Tag = "fixo",
                Font = new Font("Consolas", 25f, FontStyle.Bold)
            };
            lblSubTitulo = new Label
            {
                AutoSize = true,
                Location = new Point(BannerX + 2, 46),
                Text = "MOD REMOVER [v" + VersaoPrograma + "]",
                Tag = "fixo",
                Font = new Font("Consolas", 11f, FontStyle.Bold)
            };

            lblSub = new Label { AutoSize = true, Location = new Point(BannerX + 4, 70), Text = L("sub") };

            // ---------- Cabeçalho, canto direito: tema + idioma (posições definidas em Reposicionar) ----------
            lblIdioma = new Label { Text = L("lbl_idioma"), AutoSize = false, Size = new Size(200, 18) };
            cmbIdioma = new TemaComboBox { Font = new Font("Consolas", 10f), Width = 200 };
            cmbIdioma.Items.AddRange(Idiomas.Nomes);
            cmbIdioma.SelectedIndex = Idiomas.Atual;          // antes de ligar o evento
            cmbIdioma.SelectedIndexChanged += MudarIdioma;

            btnTema = Botao(L("tema_claro"), CorLima, 140, 28);
            btnTema.Click += AlternarTema;

            btnSobre = Botao(L("btn_sobre"), CorCiano, 90, 28);
            btnSobre.Click += (s, e) => MostrarSobre();

            // ---------- Cartão [1]: pasta do jogo ----------
            boxJogo = new CaixaNeon { Titulo = L("lbl_jogo") };
            txtJogo = CaixaTexto();
            btnDetectar = Botao(L("btn_detectar"), CorCiano, 150, 32);
            btnPasta = Botao(L("btn_procurar"), CorCiano, 150, 32);
            btnDetectar.Click += (s, e) => DetectarJogo(true);
            btnPasta.Click += EscolherPastaManual;
            boxJogo.Controls.Add(txtJogo);

            // ---------- Cartão [2]: arquivo(s) do mod ----------
            boxMod = new CaixaNeon { Titulo = L("box_mod"), AllowDrop = true };
            txtZip = CaixaTexto();
            txtZip.Text = L("sem_zip");
            txtZip.AllowDrop = true;
            btnZip = Botao(L("btn_zip"), CorAmarelo, 190, 32);
            btnLimparSel = Botao(L("btn_limpar_sel"), CorRosa, 110, 32);
            btnZip.Click += EscolherZips;
            btnLimparSel.Click += (s, e) => LimparSelecao();
            lblDica = new Label { AutoSize = false, Text = L("dica_arraste"), Font = new Font("Consolas", 8.5f) };
            boxMod.Controls.AddRange(new Control[] { txtZip, lblDica });
            boxMod.DragEnter += AoArrastar; boxMod.DragDrop += AoSoltar;
            txtZip.DragEnter += AoArrastar; txtZip.DragDrop += AoSoltar;

            // ---------- Cartão [3]: modo simulação (interruptor + legenda explicativa) ----------
            boxSim = new CaixaNeon { Titulo = L("box_sim") };
            chkSimulacao = new HudToggle { Text = L("chk_sim") };
            lblLegenda = new Label { AutoSize = false, Text = L("leg_sim"), Font = new Font("Consolas", 8.5f) };
            boxSim.Controls.AddRange(new Control[] { chkSimulacao, lblLegenda });

            // ---------- Botões de ação ----------
            btnVerificar = Botao(L("btn_verificar"), CorCiano, 100, 38);
            btnRemover = Botao(L("btn_remover"), CorRosa, 100, 38);
            btnRestaurar = Botao(L("btn_restaurar"), CorAmarelo, 100, 38);
            btnIniciar = Botao(L("btn_iniciar"), CorLima, 100, 38);
            btnLimparBk = Botao(L("btn_limpar_bk"), CorRosa, 100, 38);
            btnHistorico = Botao(L("btn_historico"), CorCiano, 100, 38);
            btnBackupTotal = Botao(L("btn_bk_total"), CorAmarelo, 100, 38);
            btnVerifSteam = Botao(L("btn_verif_steam"), CorCiano, 100, 38);
            btnVerificar.Click += VerificarClick;
            btnRemover.Click += RemoverClick;
            btnRestaurar.Click += RestaurarBackupClick;
            btnIniciar.Click += IniciarJogoClick;
            btnLimparBk.Click += LimparBackupsClick;
            btnHistorico.Click += HistoricoClick;
            btnBackupTotal.Click += BackupTotalClick;
            btnVerifSteam.Click += VerificarSteamClick;
            foreach (var b in new[] { btnVerificar, btnRemover, btnRestaurar, btnIniciar, btnLimparBk, btnHistorico, btnBackupTotal, btnVerifSteam })
                b.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            btnRemover.Enabled = false;
            boxAcoes = new PainelAcoes();
            boxAcoes.Controls.AddRange(new Control[]
            {
                btnPasta, btnDetectar, btnZip, btnLimparSel,
                btnRemover, btnVerificar, btnHistorico, btnVerifSteam,
                btnBackupTotal, btnRestaurar, btnLimparBk, btnIniciar
            });

            // ---------- Terminal (cartão grande embaixo) ----------
            boxTerminal = new CaixaNeon
            {
                AllowDrop = true,
                Titulo = ">>> >>> " + L("lbl_terminal"),
                Padding = new Padding(12, 38, 12, 14)
            };
            log = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = new Font("Consolas", 9.5f),
                DetectUrls = false,
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                AllowDrop = true
            };
            log.DragEnter += AoArrastar; log.DragDrop += AoSoltar;
            boxTerminal.DragEnter += AoArrastar; boxTerminal.DragDrop += AoSoltar;
            boxTerminal.Controls.Add(log);

            // ---------- Barra de progresso e status ----------
            progresso = new HudProgress();
            lblStatus = new Label { Text = L("status_idle"), AutoSize = true };

            Controls.AddRange(new Control[]
            {
                lblBanner, lblSub, lblIdioma, cmbIdioma, btnTema, btnSobre,
                lblSubTitulo,
                                boxJogo, boxMod, boxSim, boxAcoes,
                progresso, lblStatus, boxTerminal
            });
            Resize += (s, e) => Reposicionar();
            Reposicionar();

            // ---------- Finalização ----------
            Shown += (s, e) => { AplicarTemaNativo(); IniciarBanner(); };
            Load += (s, e) => { AplicarJanelaSalva(); DetectarJogo(false); };
            FormClosing += (s, e) => SalvarConfig();

            CarregarConfig();
            cmbIdioma.SelectedIndex = Idiomas.Atual;
            AplicarTema();
            AplicarFontes();
            AtualizarBotoes();
            Escrever(L("log_init"), CorCiano);
        }

        // =====================================================================================
        //  Helpers de criação de controles
        // =====================================================================================
        private CampoHud CaixaTexto() => new CampoHud { Font = new Font("Consolas", 10f), Size = new Size(200, 32) };

        private HudButton Botao(string t, Color cor, int w, int h)
        {
            var b = new HudButton { Text = t, Size = new Size(w, h) };
            EstilizarBotao(b, cor);
            return b;
        }

        /// <summary>Distribui os cartões empilhados (e o terminal embaixo) conforme o tamanho atual da janela.</summary>
        private void Reposicionar()
        {
            if (WindowState == FormWindowState.Minimized || boxTerminal == null || boxAcoes == null) return;

            const int mx = 20, gap = 12;
            int W = ClientSize.Width, H = ClientSize.Height;

            // Escala suave para telas menores
            float escala = Math.Max(0.82f, Math.Min(1.15f, Math.Min(W / 1180f, H / 680f)));
            string fam = Idiomas.FamiliaFonte();

            // 1. Cabeçalho direito (largura dinâmica baseada no texto atual)
            int padBtn = 24;
            int sobreW = Math.Max(75, TextRenderer.MeasureText(btnSobre.Text, btnSobre.Font).Width + padBtn);
            int temaW = Math.Max(115, TextRenderer.MeasureText(btnTema.Text, btnTema.Font).Width + padBtn);

            int maxItemCombo = 150;
            foreach (var item in cmbIdioma.Items)
            {
                int wItem = TextRenderer.MeasureText(item.ToString(), cmbIdioma.Font).Width + 36;
                if (wItem > maxItemCombo) maxItemCombo = wItem;
            }
            int comboW = Math.Max(maxItemCombo, TextRenderer.MeasureText(lblIdioma.Text, lblIdioma.Font).Width + 10);

            int comboX = W - mx - comboW;
            lblIdioma.SetBounds(comboX, 10, comboW, 16);
            cmbIdioma.SetBounds(comboX, 28, comboW, 28);
            btnTema.SetBounds(comboX - temaW - 8, 28, temaW, 28);
            btnSobre.SetBounds(comboX - temaW - sobreW - 16, 28, sobreW, 28);

            // Impede que o subtítulo verde invada os botões da direita
            int limiteSubX = btnSobre.Left - 12;
            int larguraSub = Math.Max(160, limiteSubX - (BannerX + 4));
            int alturaSub = TextRenderer.MeasureText(lblSub.Text, lblSub.Font,
                new Size(larguraSub, int.MaxValue), TextFormatFlags.WordBreak).Height + 2;

            lblSub.AutoSize = false;
            lblSub.AutoEllipsis = false;
            lblSub.SetBounds(BannerX + 4, 68, larguraSub, alturaSub);

            int topY = Math.Max(104, lblSub.Bottom + 14);
            int rightW = Math.Max(270, Math.Min(380, (int)(W * 0.31)));
            int leftW = Math.Max(320, W - 2 * mx - rightW - gap);
            int rightX = mx + leftW + gap;
            int panelH = Math.Max(420, H - topY - 16);

            // --- Coluna Esquerda (com cálculo dinâmico de altura para textos) ---
            int y = topY;
            int textoW = Math.Max(60, leftW - 28);

            // Cartão [1] Pasta do jogo
            boxJogo.SetBounds(mx, y, leftW, 74);
            txtJogo.SetBounds(14, 34, textoW, 30);
            y += 74 + 10;

            // Cartão [2] Arquivo(s) do mod (altura se adapta se a dica quebrar linha)
            int altDica = TextRenderer.MeasureText(lblDica.Text, lblDica.Font,
                new Size(textoW, int.MaxValue), TextFormatFlags.WordBreak).Height + 4;
            int altBoxMod = 68 + altDica + 6;
            boxMod.SetBounds(mx, y, leftW, altBoxMod);
            txtZip.SetBounds(14, 34, textoW, 30);
            lblDica.SetBounds(14, 68, textoW, altDica);
            y += altBoxMod + 10;

            // Cartão [3] Modo simulação (altura se adapta à legenda)
            int altLegenda = TextRenderer.MeasureText(lblLegenda.Text, lblLegenda.Font,
                new Size(textoW, int.MaxValue), TextFormatFlags.WordBreak).Height + 4;
            int altBoxSim = 58 + altLegenda + 8;
            boxSim.SetBounds(mx, y, leftW, altBoxSim);
            chkSimulacao.SetBounds(14, 32, textoW, 24);
            lblLegenda.SetBounds(14, 58, textoW, altLegenda);
            y += altBoxSim + 10;

            // Terminal ocupa todo o espaço restante até o rodapé
            int termH = Math.Max(100, H - y - 34);
            boxTerminal.SetBounds(mx, y, leftW, termH);

            int statusW = Math.Min(210, leftW / 3);
            progresso.SetBounds(mx, y + termH + 6, Math.Max(60, leftW - statusW - 10), 8);
            lblStatus.Location = new Point(mx + leftW - statusW, y + termH + 2);

            // --- Coluna Direita (Painel de Ações adaptativo na altura) ---
            boxAcoes.SetBounds(rightX, topY, rightW, panelH);
            boxAcoes.Secoes.Clear();

            float tamFonteBtn = Math.Max(8f, Math.Min(10f, 9f * escala));
            foreach (var b in new[] { btnPasta, btnDetectar, btnZip, btnLimparSel, btnVerificar, btnHistorico, btnVerifSteam, btnBackupTotal, btnRestaurar, btnLimparBk, btnIniciar })
                if (Math.Abs(b.Font.Size - tamFonteBtn) > 0.2f) b.Font = new Font(fam, tamFonteBtn, FontStyle.Bold);

            // Distribui alturas proporcionalmente ao espaço vertical disponível
            float fatorY = Math.Max(0.75f, Math.Min(1.25f, panelH / 560f));
            int hSec = (int)(20 * fatorY);
            int hBtn = Math.Max(22, (int)(28 * fatorY));
            int hBtnPeq = Math.Max(20, (int)(24 * fatorY));
            int hRem = Math.Max(32, (int)(42 * fatorY));
            int gapBtn = Math.Max(3, (int)(4 * fatorY));
            int gapSec = Math.Max(6, (int)(10 * fatorY));

            int bw = rightW - 28, bx = 14, ay = 10;

            boxAcoes.Secoes.Add(new KeyValuePair<int, string>(ay, L("sec_arquivos"))); ay += hSec;
            btnPasta.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnDetectar.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnZip.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnLimparSel.SetBounds(bx, ay, bw, hBtnPeq); ay += hBtnPeq + gapSec;

            boxAcoes.Secoes.Add(new KeyValuePair<int, string>(ay, L("sec_remocao"))); ay += hSec;
            btnRemover.SetBounds(bx, ay, bw, hRem); ay += hRem + gapSec;

            boxAcoes.Secoes.Add(new KeyValuePair<int, string>(ay, L("sec_verif"))); ay += hSec;
            btnVerificar.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnHistorico.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnVerifSteam.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapSec;

            boxAcoes.Secoes.Add(new KeyValuePair<int, string>(ay, L("sec_backup"))); ay += hSec;
            btnBackupTotal.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnRestaurar.SetBounds(bx, ay, bw, hBtn); ay += hBtn + gapBtn;
            btnLimparBk.SetBounds(bx, ay, bw, hBtnPeq); ay += hBtnPeq + gapSec;

            boxAcoes.Secoes.Add(new KeyValuePair<int, string>(ay, L("sec_executar"))); ay += hSec;
            btnIniciar.SetBounds(bx, ay, bw, Math.Max(24, panelH - ay - 10));

            boxAcoes.Invalidate();
            Invalidate();
        }


        // =====================================================================================
        //  Janela: barra de título escura, borda neon e scanlines CRT
        // =====================================================================================
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int valor, int tamanho);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int v = temaEscuro ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); } catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            if (temaEscuro)
            {
                // Scanlines muito discretas (efeito monitor CRT) no fundo da janela
                using (var pen = new Pen(Color.FromArgb(10, 0, 240, 255)))
                    for (int y = e.ClipRectangle.Top - e.ClipRectangle.Top % 3; y <= e.ClipRectangle.Bottom; y += 3)
                        g.DrawLine(pen, 0, y, ClientSize.Width, y);
            }

            // Logo do cabeçalho (icon.ico)
            if (logo != null)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, 16, 8, 76, 76);
            }

            // Linha fina do cabeçalho com trecho de destaque
            int linhaY = Math.Max(94, lblSub.Bottom + 8);
            using (var pen = new Pen(Color.FromArgb(90, CorCiano)))
                g.DrawLine(pen, 22, linhaY, ClientSize.Width - 22, linhaY);
            using (var pen = new Pen(CorDestaque, 3))
                g.DrawLine(pen, 22, linhaY, 142, linhaY);

            // Moldura fina da janela
            using (var pen = new Pen(Color.FromArgb(110, CorCiano)))
                g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        // =====================================================================================
        //  Banner: digitação rápida + glitch na inicialização
        // =====================================================================================
        private void IniciarBanner()
        {
            bannerPasso = 0;
            lblBanner.Text = "_";
            tBanner = new System.Windows.Forms.Timer { Interval = 50 };
            tBanner.Tick += BannerTick;
            tBanner.Start();
        }

        private void BannerTick(object s, EventArgs e)
        {
            bannerPasso++;
            int n = TextoBanner.Length;

            if (bannerPasso <= n)                       // fase 1: digitando letra por letra
            {
                lblBanner.Text = TextoBanner.Substring(0, bannerPasso) + "_";
                lblBanner.ForeColor = CorDestaque;
            }
            else if (bannerPasso <= n + 14)             // fase 2: glitch rápido
            {
                char[] c = TextoBanner.ToCharArray();
                int qtd = rnd.Next(1, 4);
                for (int k = 0; k < qtd; k++)
                {
                    int i = rnd.Next(n);
                    if (c[i] != ' ') c[i] = CaracteresGlitch[rnd.Next(CaracteresGlitch.Length)];
                }
                lblBanner.Text = new string(c);
                lblBanner.ForeColor = (bannerPasso % 2 == 0) ? CorRosa : CorDestaque;
                lblBanner.Left = BannerX + rnd.Next(-3, 4);
            }
            else                                        // fase 3: estabiliza
            {
                lblBanner.Text = TextoBanner;
                lblBanner.ForeColor = CorDestaque;
                lblBanner.Left = BannerX;
                tBanner.Stop();
                tBanner.Dispose();
                tBanner = null;
            }
        }

        // =====================================================================================
        //  Temas (Modo Escuro / Modo Claro)
        // =====================================================================================
        private static void DefinirPaleta(bool escuro)
        {
            TemaClaroAtivo = !escuro;
            if (escuro)
            {
                CorFundo = Color.FromArgb(8, 9, 13); CorCaixa = Color.FromArgb(13, 16, 23);
                CorPainel = Color.FromArgb(17, 20, 29); CorCiano = Color.FromArgb(0, 240, 255);
                CorLima = Color.FromArgb(182, 255, 0); CorAmarelo = Color.FromArgb(252, 238, 9);
                CorRosa = Color.FromArgb(255, 42, 109); CorTexto = Color.FromArgb(200, 210, 220);
                CorLog = Color.FromArgb(3, 8, 6); CorHover = Color.FromArgb(40, 44, 58);
                CorDestaque = Color.FromArgb(252, 238, 9); CorLaranja = Color.FromArgb(255, 140, 0);
                BtnInfo = CorCiano; BtnAccent = CorAmarelo; BtnDanger = CorRosa; BtnGo = CorLima;
                CorRotulo = CorAmarelo; CorBordaCard = CorCiano;
            }
            else
            {
                // Tema claro "Arasaka": fundo cinza-azulado, cartões brancos, destaque vermelho e botões corporativos
                CorFundo = Color.FromArgb(228, 232, 238); CorCaixa = Color.FromArgb(255, 255, 255);
                CorPainel = Color.FromArgb(241, 244, 248); CorCiano = Color.FromArgb(0, 45, 98);
                CorLima = Color.FromArgb(0, 110, 55); CorAmarelo = Color.FromArgb(170, 90, 0);
                CorRosa = Color.FromArgb(200, 16, 46); CorTexto = Color.FromArgb(38, 44, 56);
                CorLog = Color.FromArgb(246, 248, 251); CorHover = Color.FromArgb(221, 226, 234);
                CorDestaque = Color.FromArgb(200, 16, 46); CorLaranja = Color.FromArgb(214, 90, 0);
                BtnInfo = Color.FromArgb(0, 45, 98);      // azul-marinho
                BtnAccent = Color.FromArgb(0, 102, 128);  // azul-petróleo
                BtnDanger = Color.FromArgb(200, 16, 46);  // vermelho
                BtnGo = Color.FromArgb(0, 118, 64);       // verde
                CorRotulo = Color.FromArgb(84, 98, 120);  // cinza-azulado
                CorBordaCard = Color.FromArgb(96, 112, 142);
            }
        }

        // "Papel" de cor: permite recolorir o histórico do terminal quando o tema muda
        private static int PapelDaCor(Color c)
        {
            if (c == CorCiano) return 0;
            if (c == CorLima) return 1;
            if (c == CorAmarelo) return 2;
            if (c == CorRosa) return 3;
            return 4;
        }

        private static Color CorDoPapel(int papel)
        {
            switch (papel)
            {
                case 0: return CorCiano;
                case 1: return CorLima;
                case 2: return CorAmarelo;
                case 3: return CorRosa;
                default: return CorTexto;
            }
        }

        private static void EstilizarBotao(HudButton b, Color cor)
        {
            b.Cor = cor;
            b.Solido = TemaClaroAtivo;
            b.CorBase = CorPainel;
            b.ForeColor = cor;
            b.Invalidate();
        }

        private void AlternarTema(object s, EventArgs e)
        {
            temaEscuro = !temaEscuro;
            AplicarTema();
        }

        /// <summary>Aplica a paleta atual a TODOS os controles na hora.</summary>
        private void AplicarTema()
        {
            DefinirPaleta(temaEscuro);

            BackColor = CorFundo;
            ForeColor = CorTexto;
            lblBanner.ForeColor = CorDestaque;
            lblSubTitulo.ForeColor = CorTexto;
            boxAcoes.BackColor = CorCaixa;
            boxAcoes.CorBorda = CorBordaCard;
            boxAcoes.CorDestaque = CorDestaque;
            boxAcoes.Invalidate();
            lblSub.ForeColor = CorCiano;
            lblIdioma.ForeColor = CorRotulo;
            lblStatus.ForeColor = CorCiano;
            lblDica.ForeColor = CorTexto;
            lblLegenda.ForeColor = CorTexto;
            chkSimulacao.ForeColor = CorTexto;
            chkSimulacao.Cor = BtnAccent;
            chkSimulacao.CorTrilho = Hud.Misturar(CorCaixa, CorTexto, 0.45f);
            chkSimulacao.Invalidate();

            foreach (var caixa in new[] { boxJogo, boxMod, boxSim, boxTerminal })
            {
                caixa.BackColor = CorCaixa;
                caixa.CorBorda = CorBordaCard;
                caixa.CorTitulo = CorDestaque;
                caixa.Invalidate();
            }
            boxTerminal.CorTitulo = temaEscuro ? CorLaranja : CorDestaque;   // cabeçalho do terminal em setas alaranjadas

            foreach (var t in new[] { txtJogo, txtZip }) { t.BackColor = CorPainel; t.ForeColor = CorCiano; t.CorBorda = CorCiano; t.CorMarca = CorDestaque; t.Invalidate(); }

            EstilizarBotao(btnDetectar, BtnInfo);
            EstilizarBotao(btnPasta, BtnInfo);
            EstilizarBotao(btnZip, BtnAccent);
            EstilizarBotao(btnVerificar, BtnInfo);
            EstilizarBotao(btnRemover, BtnDanger);
            btnRemover.Solido = true;
            EstilizarBotao(btnRestaurar, BtnAccent);
            EstilizarBotao(btnIniciar, BtnGo);
            EstilizarBotao(btnLimparBk, BtnDanger);
            EstilizarBotao(btnHistorico, BtnInfo);
            EstilizarBotao(btnBackupTotal, BtnAccent);
            EstilizarBotao(btnLimparSel, BtnDanger);
            EstilizarBotao(btnSobre, BtnInfo);
            EstilizarBotao(btnVerifSteam, BtnInfo);
            EstilizarBotao(btnTema, temaEscuro ? CorLima : BtnInfo);

            cmbIdioma.BackColor = CorPainel;
            cmbIdioma.ForeColor = CorCiano;
            cmbIdioma.CorBorda = CorCiano;
            cmbIdioma.CorSeta = CorDestaque;
            cmbIdioma.CorSelecaoFundo = CorCiano;
            cmbIdioma.CorSelecaoTexto = CorFundo;
            cmbIdioma.Invalidate();

            progresso.BackColor = CorPainel;
            progresso.Cor = CorDestaque;
            progresso.CorTrilho = Hud.Misturar(CorCaixa, CorCiano, 0.35f);
            progresso.Invalidate();
            log.BackColor = CorLog;

            AtualizarTextoTema();
            ReconstruirLog();                       // recolore o histórico do terminal
            if (IsHandleCreated) AplicarTemaNativo();
            Invalidate(true);
        }

        /// <summary>O botão mostra o nome do tema para o qual vai alternar (no idioma atual).</summary>
        private void AtualizarTextoTema() => btnTema.Text = L(temaEscuro ? "tema_claro" : "tema_escuro");

        /// <summary>Ajustes nativos do Windows: barra de título, barras de rolagem, lista do ComboBox e barra de progresso.</summary>
        private void AplicarTemaNativo()
        {
            try { int v = temaEscuro ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); } catch { }
            try
            {
                SetWindowTheme(log.Handle, temaEscuro ? "DarkMode_Explorer" : "Explorer", null);
                SetWindowTheme(cmbIdioma.Handle, temaEscuro ? "DarkMode_CFD" : null, temaEscuro ? "Combobox" : null);
            }
            catch { }
        }

        // =====================================================================================
        //  Idiomas (UI)
        // =====================================================================================
        /// <summary>Texto traduzido no idioma atual; com argumentos aplica string.Format ({0}, {1}...).</summary>
        private static string L(string chave, params object[] args)
        {
            string t = Idiomas.T(chave);
            return args.Length == 0 ? t : string.Format(t, args);
        }

        private void MudarIdioma(object s, EventArgs e)
        {
            if (cmbIdioma.SelectedIndex < 0) return;
            Idiomas.Atual = cmbIdioma.SelectedIndex;
            AplicarIdioma();
        }

        /// <summary>Reaplica todos os textos da interface no idioma atual (instantâneo).</summary>
        private void AplicarIdioma()
        {
            lblSub.Text = L("sub");
            lblIdioma.Text = L("lbl_idioma");
            boxJogo.Titulo = L("lbl_jogo");
            boxMod.Titulo = L("box_mod");
            boxSim.Titulo = L("box_sim");
            boxTerminal.Titulo = ">>> >>> " + L("lbl_terminal");
            btnDetectar.Text = L("btn_detectar");
            btnPasta.Text = L("btn_procurar");
            btnZip.Text = L("btn_zip");
            lblDica.Text = L("dica_arraste");
            chkSimulacao.Text = L("chk_sim");
            lblLegenda.Text = L("leg_sim");
            btnVerificar.Text = L("btn_verificar");
            btnRemover.Text = L("btn_remover");
            btnRestaurar.Text = L("btn_restaurar");
            btnIniciar.Text = L("btn_iniciar");
            btnLimparBk.Text = L("btn_limpar_bk");
            btnHistorico.Text = L("btn_historico");
            btnBackupTotal.Text = L("btn_bk_total");
            btnLimparSel.Text = L("btn_limpar_sel");
            btnSobre.Text = L("btn_sobre");
            btnVerifSteam.Text = L("btn_verif_steam");
            AtualizarTextoTema();
            AtualizarCampoZips();
            if (!emExecucao) lblStatus.Text = L("status_idle");
            AplicarFontes();
            Reposicionar();
            Refresh();
            foreach (var caixa in new[] { boxJogo, boxMod, boxSim, boxTerminal }) caixa.Invalidate();
        }

        /// <summary>Usa fonte com suporte a chinês/japonês quando necessário (o banner mantém Consolas).</summary>
        private void AplicarFontes() => AplicarFonteRec(this, Idiomas.FamiliaFonte());

        private static void AplicarFonteRec(Control c, string familia)
        {
            if ((c.Tag as string) != "fixo" && c.Font.FontFamily.Name != familia)
                c.Font = new Font(familia, c.Font.Size, c.Font.Style);
            foreach (Control filho in c.Controls) AplicarFonteRec(filho, familia);
        }

        // =====================================================================================
        //  Terminal de logs (thread-safe, recolorível)
        // =====================================================================================
        private void Escrever(string msg, Color? cor = null, bool comHora = true, bool negrito = false)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Escrever(msg, cor, comHora, negrito))); return; }
            Color c = cor ?? CorLima;
            string linha = (comHora ? "[" + DateTime.Now.ToString("HH:mm:ss") + "] " : "") + msg;
            linhasLog.Add(new LinhaLog { Texto = linha, Papel = PapelDaCor(c), Negrito = negrito });
            AnexarLinha(linha, c, negrito, true);
        }

        private void AnexarLinha(string linha, Color cor, bool negrito, bool rolar)
        {
            log.SelectionStart = log.TextLength;
            log.SelectionColor = cor;
            if (negrito) log.SelectionFont = new Font(log.Font, FontStyle.Bold);
            log.AppendText(linha + Environment.NewLine);
            if (negrito) log.SelectionFont = log.Font;
            if (rolar)
            {
                log.SelectionStart = log.TextLength;
                log.ScrollToCaret();
            }
        }

        private void ReconstruirLog()
        {
            log.SuspendLayout();
            log.Clear();
            foreach (var l in linhasLog) AnexarLinha(l.Texto, CorDoPapel(l.Papel), l.Negrito, false);
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
            log.ResumeLayout();
        }

        private void Status(string t)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Status(t))); return; }
            lblStatus.Text = t;
        }

        // =====================================================================================
        //  Detecção do jogo (Steam, GOG e Epic)
        // =====================================================================================
        private static bool PastaValida(string p) =>
            !string.IsNullOrWhiteSpace(p) && Directory.Exists(p) &&
            File.Exists(Path.Combine(p, "bin", "x64", "Cyberpunk2077.exe"));

        private string RaizJogo() => Path.GetFullPath(txtJogo.Text).TrimEnd('\\');

        private void DetectarJogo(bool avisarSeFalhar)
        {
            var validas = CandidatosDoRegistro().Where(PastaValida).Select(Path.GetFullPath)
                                                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (validas.Count > 0)
            {
                if (avisarSeFalhar)   // clique em AUTO-DETECTAR: confirma no terminal. Na abertura do programa, fica em silêncio
                {
                    Escrever(L("log_jogo_ok", validas[0]));
                    foreach (var outra in validas.Skip(1)) Escrever(L("log_jogo_outra", outra), CorAmarelo);   // ex.: Steam e Epic ao mesmo tempo
                }
                DefinirPastaJogo(validas[0]);
                return;
            }
            Escrever(L("log_jogo_nao"), CorAmarelo);
            if (avisarSeFalhar)
                MessageBox.Show(L("msg_jogo_nao"), L("cap_deteccao"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private IEnumerable<string> CandidatosDoRegistro()
        {
            var lista = new List<string>();

            // GOG Galaxy e Steam (uninstall) em ambas as visões do Registro (32/64 bits)
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                lista.Add(LerReg(RegistryHive.LocalMachine, view, @"SOFTWARE\GOG.com\Games\" + IdGog, "path"));
                lista.Add(LerReg(RegistryHive.LocalMachine, view, @"SOFTWARE\WOW6432Node\GOG.com\Games\" + IdGog, "path"));
                lista.Add(LerReg(RegistryHive.LocalMachine, view,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + IdSteam, "InstallLocation"));
            }

            // Pasta da Steam + bibliotecas adicionais (libraryfolders.vdf)
            var raizesSteam = new List<string>
            {
                LerReg(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath"),
                LerReg(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                LerReg(RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Valve\Steam", "SteamPath")
            };
            foreach (var raiz in raizesSteam.Where(r => !string.IsNullOrEmpty(r)).Distinct())
            {
                lista.Add(Path.Combine(raiz, "steamapps", "common", "Cyberpunk 2077"));
                var vdf = Path.Combine(raiz, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        lista.Add(Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common", "Cyberpunk 2077"));
                }
                catch { /* ignora VDF ilegível */ }
            }
            lista.AddRange(CandidatosEpic());   // Epic Games Store
            return lista.Where(x => !string.IsNullOrEmpty(x)).Distinct();
        }

        /// <summary>
        /// Epic Games Store: o launcher guarda o local de cada jogo instalado em arquivos .item
        /// (ProgramData\Epic\EpicGamesLauncher\Data\Manifests) e a lista dos instalados em LauncherInstalled.dat.
        /// </summary>
        private static IEnumerable<string> CandidatosEpic()
        {
            var lista = new List<string>();
            var pastasManifestos = new List<string>();
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);   // C:\ProgramData

            // Pasta de dados do launcher indicada no Registro + local padrão
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                foreach (var chave in new[] { @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", @"SOFTWARE\Epic Games\EpicGamesLauncher" })
                {
                    string dados = LerReg(RegistryHive.LocalMachine, view, chave, "AppDataPath");
                    if (!string.IsNullOrEmpty(dados)) pastasManifestos.Add(Path.Combine(dados, "Manifests"));
                }
            }
            pastasManifestos.Add(Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests"));

            var rx = new Regex(@"""InstallLocation""\s*:\s*""((?:[^""\\]|\\.)*)""");
            Func<string, string> desescapar = v => { try { return Regex.Unescape(v); } catch { return v.Replace(@"\\", @"\"); } };

            foreach (var pasta in pastasManifestos.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(pasta)) continue;
                    foreach (var item in Directory.EnumerateFiles(pasta, "*.item"))
                    {
                        string texto = File.ReadAllText(item);
                        if (texto.IndexOf("Cyberpunk", StringComparison.OrdinalIgnoreCase) < 0) continue;   // só o manifesto do Cyberpunk
                        var m = rx.Match(texto);
                        if (m.Success) lista.Add(desescapar(m.Groups[1].Value));
                    }
                }
                catch { }
            }

            // Lista de jogos instalados (a validação pelo executável escolhe o Cyberpunk entre eles)
            try
            {
                string dat = Path.Combine(programData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
                if (File.Exists(dat))
                    foreach (Match m in rx.Matches(File.ReadAllText(dat)))
                        lista.Add(desescapar(m.Groups[1].Value));
            }
            catch { }

            return lista.Where(x => !string.IsNullOrEmpty(x)).Distinct();
        }

        private static string LerReg(RegistryHive hive, RegistryView view, string subchave, string valor)
        {
            try
            {
                using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (var k = baseKey.OpenSubKey(subchave))
                    return k?.GetValue(valor) as string;
            }
            catch { return null; }
        }

        private void EscolherPastaManual(object s, EventArgs e)
        {
            using (var d = new FolderBrowserDialog { Description = L("dlg_pasta") })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                if (!PastaValida(d.SelectedPath))
                {
                    MessageBox.Show(L("msg_pasta_inv"), L("cap_pasta_inv"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Escrever(L("log_pasta_manual", d.SelectedPath));
                DefinirPastaJogo(Path.GetFullPath(d.SelectedPath));
            }
        }

        /// <summary>Define a pasta do jogo e reanalisa os ZIPs já selecionados.</summary>
        private void DefinirPastaJogo(string pasta)
        {
            txtJogo.Text = pasta;
            if (zips.Count > 0) AnalisarZips();
            AtualizarBotoes();
        }

        // =====================================================================================
        //  Seleção dos ZIPs (múltipla) + arrastar e soltar
        // =====================================================================================
        private List<string> PedirZips(string titulo)
        {
            using (var d = new OpenFileDialog { Filter = L("filtro_zip"), Title = titulo, Multiselect = true })
                return d.ShowDialog() == DialogResult.OK ? d.FileNames.ToList() : null;
        }

        private void EscolherZips(object s, EventArgs e)
        {
            var sel = PedirZips(L("dlg_zip"));
            if (sel != null) DefinirZips(sel);
        }

        private void AoArrastar(object s, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void AoSoltar(object s, DragEventArgs e)
        {
            var arqs = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (arqs != null) DefinirZips(arqs);
        }

        /// <summary>Formatos de mod aceitos (lidos pela biblioteca SharpCompress).</summary>
        private static bool ExtensaoSuportada(string arquivo)
        {
            string ext = Path.GetExtension(arquivo);
            return ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".rar", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".7z", StringComparison.OrdinalIgnoreCase);
        }

        private void DefinirZips(IEnumerable<string> arquivos)
        {
            var novos = arquivos.Where(ExtensaoSuportada)
                                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (novos.Count == 0) { Escrever(L("log_ignorado"), CorAmarelo); return; }

            // A seleção é ACUMULATIVA: escolher/arrastar de novo ADICIONA à lista (use LIMPAR para recomeçar)
            var adicionados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in novos)
            {
                if (zips.Contains(n, StringComparer.OrdinalIgnoreCase)) continue;
                zips.Add(n);
                adicionados.Add(n);
            }
            AtualizarCampoZips();
            AnalisarZips(adicionados);   // mostra só os mods que acabaram de entrar na lista
        }

        private void LimparSelecao()
        {
            zips.Clear();
            alvos.Clear();
            donoDoArquivo.Clear();
            modsAlvo = 0;
            AtualizarCampoZips();
            AtualizarBotoes();
            Escrever(L("log_sel_limpa"), CorCiano);
        }

        private void AtualizarCampoZips() =>
            txtZip.Text = zips.Count == 0 ? L("sem_zip") : (zips.Count == 1 ? zips[0] : L("n_zips", zips.Count));

        // =====================================================================================
        //  Mapeamento dos ZIPs, conflitos e análise
        // =====================================================================================
        /// <summary>Detecta pasta "embrulho" comum no ZIP (ex.: ModX\archive\pc\mod\...). Retorna null se não houver.</summary>
        private static string DetectarEmbrulho(List<string> arquivos)
        {
            var primeiros = arquivos.Where(a => a.Contains('\\')).Select(a => a.Substring(0, a.IndexOf('\\'))).Distinct().ToList();
            if (primeiros.Count == 1 &&
                arquivos.All(a => a.StartsWith(primeiros[0] + "\\", StringComparison.OrdinalIgnoreCase)) &&
                !PastasProtegidas.Contains(primeiros[0]))
                return primeiros[0];
            return null;
        }

        /// <summary>Resolve o caminho dentro do jogo; bloqueia fuga de diretório (zip-slip) e ignora backups e arquivos inexistentes.</summary>
        private static string Resolver(string raiz, string rel)
        {
            try
            {
                string completo = Path.GetFullPath(Path.Combine(raiz, rel));
                if (!completo.StartsWith(raiz + "\\", StringComparison.OrdinalIgnoreCase)) return null;
                if (completo.Substring(raiz.Length + 1).StartsWith(PastaBackupRaiz, StringComparison.OrdinalIgnoreCase)) return null;
                return File.Exists(completo) ? completo : null;
            }
            catch { return null; }
        }

        // Arquivos soltos (fora de qualquer pasta) cujo tipo é inequivocamente de mod
        private static readonly string[] ExtensoesSoltasDeMod = { ".archive", ".xl", ".reds", ".tweak", ".lua" };

        /// <summary>
        /// Regra de leitura dos pacotes: só conta o que está DENTRO de uma pasta de mod do jogo
        /// (archive, bin, r6, red4ext, mods, engine), qualquer que seja a extensão (.txt, .md, .json, .ini...).
        /// Arquivos fora dessas pastas (leia-me, créditos, imagens, instalador FOMOD...) são ignorados.
        /// Exceção: arquivos soltos de tipo inequívoco (.archive, .xl, .reds, .tweak, .lua) continuam valendo,
        /// porque alguns mods os trazem sem pastas.
        /// </summary>
        private static bool EhArquivoDoMod(string rel)
        {
            string[] seg = rel.Split('\\');
            for (int k = 0; k < seg.Length - 1; k++)
                if (RaizesConhecidas.Contains(seg[k], StringComparer.OrdinalIgnoreCase)) return true;
            return ExtensoesSoltasDeMod.Contains(Path.GetExtension(seg[seg.Length - 1]), StringComparer.OrdinalIgnoreCase);
        }

        // Pastas de primeiro nível do jogo onde os mods são instalados
        private static readonly string[] RaizesConhecidas = { "archive", "bin", "r6", "red4ext", "mods", "engine" };

        /// <summary>
        /// Caminhos possíveis, dentro do jogo, para uma entrada do pacote (do mais provável ao menos provável):
        /// o caminho exato, sem a pasta "embrulho", a partir de uma pasta raiz conhecida (archive, bin, r6...) e,
        /// para arquivos soltos, a pasta padrão do tipo (.archive/.xl, .reds, .tweak/.yaml, .lua).
        /// </summary>
        private static IEnumerable<string> CaminhosCandidatos(string rel, string embrulho)
        {
            yield return rel;
            if (embrulho != null) yield return rel.Substring(embrulho.Length + 1);

            string[] seg = rel.Split('\\');
            for (int k = 1; k < seg.Length - 1; k++)
                if (RaizesConhecidas.Contains(seg[k], StringComparer.OrdinalIgnoreCase))
                {
                    yield return string.Join("\\", seg, k, seg.Length - k);
                    break;
                }

            string nome = seg[seg.Length - 1];
            string ext = Path.GetExtension(nome).ToLowerInvariant();
            if (ext == ".archive" || ext == ".xl") yield return @"archive\pc\mod\" + nome;
            else if (ext == ".reds") { yield return @"r6\scripts\" + rel; yield return @"r6\scripts\" + nome; }
            else if (ext == ".tweak") { yield return @"r6\tweaks\" + rel; yield return @"r6\tweaks\" + nome; }
            else if (ext == ".lua") yield return @"bin\x64\plugins\cyber_engine_tweaks\mods\" + rel;
        }

        /// <summary>Abre cada ZIP (somente leitura) e mapeia os arquivos internos contra a pasta do jogo.</summary>
        private List<ModInfo> LerMods(string raiz, IEnumerable<string> arquivosZip)
        {
            var lista = new List<ModInfo>();
            foreach (var caminho in arquivosZip)
            {
                try
                {
                    var mod = new ModInfo { Nome = Path.GetFileName(caminho), Caminho = caminho };
                    using (var zip = ArchiveFactory.OpenArchive(caminho))   // .zip, .rar ou .7z (somente leitura)
                    {
                        var todos = zip.Entries.Where(en => !en.IsDirectory && !string.IsNullOrEmpty(en.Key))
                                               .Select(en => en.Key.Replace('/', '\\').TrimStart('\\')).ToList();
                        var arquivos = todos.Where(EhArquivoDoMod).ToList();   // só o que está dentro das pastas de mod conta
                        mod.Ignorados = todos.Count - arquivos.Count;
                        string embrulho = DetectarEmbrulho(arquivos);
                        foreach (var rel in arquivos)
                        {
                            string relInst = embrulho != null ? rel.Substring(embrulho.Length + 1) : rel;
                            string achado = null;
                            foreach (var candidato in CaminhosCandidatos(rel, embrulho))
                            {
                                achado = Resolver(raiz, candidato);
                                if (achado != null) break;
                            }
                            mod.Itens.Add(new ItemMod
                            {
                                Rel = achado != null ? achado.Substring(raiz.Length + 1) : relInst,
                                Instalado = achado
                            });
                        }
                    }
                    lista.Add(mod);
                }
                catch (Exception ex)
                {
                    Escrever(L("log_err_zip", Path.GetFileName(caminho) + " - " + ex.Message), CorRosa);
                }
            }
            return lista;
        }

        /// <summary>Alerta quando dois ZIPs diferentes contêm o mesmo arquivo (mesmo caminho de instalação).</summary>
        private void DetectarConflitos(List<ModInfo> mods)
        {
            if (mods.Count < 2) return;
            var mapa = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in mods)
            {
                foreach (var rel in m.Itens.Select(i => i.Rel).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    List<string> donos;
                    if (!mapa.TryGetValue(rel, out donos)) { donos = new List<string>(); mapa[rel] = donos; }
                    donos.Add(m.Nome);
                }
            }
            var conflitos = mapa.Where(kv => kv.Value.Count > 1).ToList();
            if (conflitos.Count == 0) return;

            Escrever(L("log_conflito_cab", conflitos.Count), CorRosa, true, true);
            foreach (var c in conflitos.Take(100))
                Escrever(L("log_conflito_item", c.Key.Replace('\\', '/'), string.Join("  +  ", c.Value.ToArray())), CorAmarelo);
            if (conflitos.Count > 100) Escrever(L("log_e_mais", conflitos.Count - 100), CorAmarelo);
        }

        /// <summary>Executada ao selecionar os ZIPs: mostra o resumo, conflitos e prepara a lista de remoção.</summary>
        private void AnalisarZips(HashSet<string> soMostrar = null)
        {
            alvos.Clear();
            donoDoArquivo.Clear();
            modsAlvo = 0;
            AtualizarBotoes();
            if (zips.Count == 0) return;
            if (!PastaValida(txtJogo.Text)) { Escrever(L("log_err_pasta"), CorRosa); return; }

            string raiz = RaizJogo();

            var mods = LerMods(raiz, zips);
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nomesUsados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in mods)
            {
                string nomePasta = NomeUnicoDePasta(Path.GetFileNameWithoutExtension(m.Nome), nomesUsados);
                int instalados = m.Itens.Count(i => i.Instalado != null);
                bool mostrar = soMostrar == null || soMostrar.Contains(m.Caminho);

                // Mesma linha da verificação: verde se todos os arquivos do mod estão no jogo, rosa nos demais casos
                if (mostrar) { var st = LinhaDoMod(m.Nome, instalados, m.Itens.Count); Escrever(st.Key, st.Value); }

                if (instalados > 0) RegistrarNoHistorico(raiz, m);
                if (instalados == 0) { if (mostrar) Escrever(L("log_pacote_zero", m.Nome), CorAmarelo); }
                else modsAlvo++;
                foreach (var i in m.Itens.Where(i => i.Instalado != null))
                    if (vistos.Add(i.Instalado))
                    {
                        alvos.Add(new KeyValuePair<string, string>(i.Rel, i.Instalado));
                        donoDoArquivo[i.Instalado] = nomePasta;
                    }
            }
            DetectarConflitos(mods);
            if (alvos.Count == 0) Escrever(L("log_nada"), CorAmarelo);
            else Escrever(L("log_alvos_total", alvos.Count, modsAlvo), CorLima, true, true);
            AtualizarBotoes();
        }

        // =====================================================================================
        //  VERIFICADOR DE INSTALAÇÃO (lote)
        // =====================================================================================
        private async void VerificarClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // Usa os ZIPs já selecionados; se não houver nenhum, pergunta agora (seleção múltipla)
            var lista = zips.Count > 0 ? zips.ToList() : PedirZips(L("dlg_verificar"));
            if (lista == null || lista.Count == 0) return;

            string raiz = RaizJogo();
            SetOcupado(true);
            try { await Task.Run(() => ExecutarVerificacao(raiz, lista)); }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            SetOcupado(false);
        }

        /// <summary>Texto e cor da linha de status de um mod: verde = todos os arquivos no jogo; rosa = desinstalado ou parcial.</summary>
        private static KeyValuePair<string, Color> LinhaDoMod(string nome, int presentes, int total)
        {
            if (total > 0 && presentes == total) return new KeyValuePair<string, Color>(L("log_ver_linha", nome, presentes, total), CorLima);
            if (presentes == 0) return new KeyValuePair<string, Color>(L("log_ver_nao", nome, total), CorRosa);
            return new KeyValuePair<string, Color>(L("log_ver_parcial", nome, presentes, total), CorRosa);
        }

        private void ExecutarVerificacao(string raiz, List<string> lista)
        {
            Escrever("------------------------------------------------------------", CorCiano);
            Status(L("st_verificando"));

            var mods = LerMods(raiz, lista);
            int instalados = 0;
            foreach (var m in mods)
            {
                int presentes = m.Itens.Count(x => x.Instalado != null);
                int ausentes = m.Itens.Count - presentes;
                bool completo = m.Itens.Count > 0 && ausentes == 0;
                if (completo) instalados++;

                // Uma linha por mod: verde se TODOS os arquivos estão no jogo, rosa caso contrário
                var linhaMod = LinhaDoMod(m.Nome, presentes, m.Itens.Count);
                Escrever(linhaMod.Key, linhaMod.Value);

                // Instalação parcial: lista só os arquivos que faltam (até 10), para saber o que ficou de fora
                if (presentes > 0 && ausentes > 0)
                {
                    foreach (var falta in m.Itens.Where(x => x.Instalado == null).Take(10))
                        Escrever("   " + L("log_ausente", falta.Rel.Replace('\\', '/')), CorRosa);
                    if (ausentes > 10) Escrever(L("log_e_mais", ausentes - 10), CorRosa);
                }

                if (presentes > 0) RegistrarNoHistorico(raiz, m);
            }

            DetectarConflitos(mods);
            if (mods.Count > 1) Escrever(L("log_resumo_lote", instalados, mods.Count), CorCiano);
            Status(L("st_ver_ok"));
        }

        // =====================================================================================
        //  REMOÇÃO COM BACKUP (lote)
        // =====================================================================================
        private async void RemoverClick(object s, EventArgs e)
        {
            if (Process.GetProcessesByName("Cyberpunk2077").Length > 0)
            {
                MessageBox.Show(L("msg_aberto_rem"), L("cap_jogo_aberto"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool simular = chkSimulacao.Checked;
            string msg = simular ? L("msg_conf_sim_n", alvos.Count, modsAlvo) : L("msg_conf_rem_n", alvos.Count, modsAlvo);
            if (MessageBox.Show(msg, L("cap_conf"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string raiz = RaizJogo();
            var lista = alvos.ToList();
            var donos = new Dictionary<string, string>(donoDoArquivo, StringComparer.OrdinalIgnoreCase);
            SetOcupado(true);
            try { await Task.Run(() => Executar(raiz, lista, simular, donos)); }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            if (!simular) { alvos.Clear(); SincronizarHistorico(raiz); }   // após remover de verdade, a lista e o histórico ficam obsoletos
            SetOcupado(false);
        }

        /// <summary>
        /// Para cada arquivo: COPIA para o backup (conferindo o tamanho) -> DELETA com até 3 tentativas
        /// -> CONFIRMA que o original sumiu. Depois limpa pastas órfãs e faz uma verificação final.
        /// </summary>
        private void Executar(string raiz, List<KeyValuePair<string, string>> lista, bool simular, Dictionary<string, string> donos = null)
        {
            string backup = Path.Combine(raiz, PastaBackupRaiz, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Escrever("------------------------------------------------------------", CorCiano);

            if (!simular)
            {
                Directory.CreateDirectory(backup);
                try { File.WriteAllText(Path.Combine(backup, MarcadorPorMod), "1"); } catch { }   // backup com uma pasta por mod
            }
            else Escrever(L("log_sim_aviso"), CorAmarelo);

            int ok = 0, falhas = 0, i = 0;
            var detalhes = new StringBuilder();   // lista completa, arquivo por arquivo: vai só para o log salvo no backup
            var ordemMods = new List<string>();
            var porMod = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);   // [0] = removidos, [1] = falhas
            var pastasAfetadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Invoke(new Action(() => { progresso.Maximum = Math.Max(1, lista.Count); progresso.Value = 0; }));

            foreach (var alvo in lista)
            {
                i++;
                string vis = alvo.Key.Replace('\\', '/');
                Status(L("st_processando", i, lista.Count, Path.GetFileName(alvo.Value)));

                string modPasta = null;
                if (donos != null) donos.TryGetValue(alvo.Value, out modPasta);
                if (string.IsNullOrEmpty(modPasta)) modPasta = L("rs_sem_mod");
                int[] cont;
                if (!porMod.TryGetValue(modPasta, out cont)) { cont = new int[2]; porMod[modPasta] = cont; ordemMods.Add(modPasta); }

                try
                {
                    if (simular)
                    {
                        Escrever(L("log_seria", vis), CorAmarelo);
                    }
                    else
                    {
                        // 1) BACKUP primeiro, com conferência de tamanho (se falhar, o arquivo NÃO é apagado)
                        string dest = Path.Combine(backup, modPasta, alvo.Key);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.Copy(alvo.Value, dest, true);
                        if (new FileInfo(dest).Length != new FileInfo(alvo.Value).Length)
                            throw new IOException(L("err_tamanho_bk"));

                        // 2) DELETE com tentativas
                        ApagarComTentativas(alvo.Value);

                        // 3) CONFIRMAR que o original saiu da pasta do jogo
                        if (File.Exists(alvo.Value))
                            throw new IOException(L("err_ainda_existe"));
                        detalhes.AppendLine(L("log_removido", vis));
                    }
                    pastasAfetadas.Add(Path.GetDirectoryName(alvo.Value));
                    ok++; cont[0]++;
                }
                catch (Exception ex)
                {
                    falhas++; cont[1]++;
                    string msgFalha = L("log_falha", vis, ex.Message);
                    Escrever(msgFalha, CorRosa);   // falhas aparecem sempre, em rosa
                    detalhes.AppendLine(msgFalha);
                }
                int v = i;
                BeginInvoke(new Action(() => progresso.Value = Math.Min(v, progresso.Maximum)));
            }

            if (!simular)
            {
                // 4) Limpeza de pastas órfãs (em silêncio; o número vai para o log salvo no backup)
                Status(L("st_limpando"));
                int pastasRemovidas = 0;
                foreach (var p in pastasAfetadas.OrderByDescending(x => x.Length))
                    pastasRemovidas += LimparPastasVazias(p, raiz, true);
                detalhes.AppendLine(L("log_concluido_rem", ok, falhas, pastasRemovidas));

                // 5) Só avisa se algo ficou no jogo; se tudo saiu, as linhas "removido" já dizem isso
                int restantes = lista.Count(a => File.Exists(a.Value));
                if (restantes > 0) Escrever(L("log_verif_final", restantes, lista.Count), CorRosa, true, true);

                // Uma linha por mod
                foreach (var nome in ordemMods)
                {
                    var c = porMod[nome];
                    if (c[1] == 0) Escrever(L("log_mod_removido", nome, c[0]), CorLima);
                    else Escrever(L("log_mod_removido_parcial", nome, c[0], c[0] + c[1]), CorRosa);
                }
            }

            // Fechamento claro
            if (simular)
            {
                Escrever(L("log_sim_final", ordemMods.Count, ok), CorAmarelo, true, true);
            }
            else if (falhas == 0)
            {
                Escrever(L("log_rem_final", ordemMods.Count, ok), CorLima, true, true);
                Escrever(L("log_rem_backup", backup), CorCiano);
                Escrever(L("log_rem_desfazer"), CorCiano);
            }
            else
            {
                Escrever(L("log_rem_final_falhas", ok, falhas), CorAmarelo, true, true);
                Escrever(L("log_rem_backup", backup), CorCiano);
            }
            Status(L("st_concluido"));

            if (!simular && Directory.Exists(backup))
            {
                try   // o log salvo no backup leva também a lista completa, arquivo por arquivo
                {
                    string texto = "";
                    Invoke(new Action(() => texto = log.Text));
                    File.WriteAllText(Path.Combine(backup, "log_remocao.txt"),
                        texto + Environment.NewLine + Environment.NewLine + "==== DETALHES ====" + Environment.NewLine + detalhes);
                }
                catch { }
            }
        }

        /// <summary>Tenta apagar até 3 vezes e só retorna se o arquivo realmente deixou de existir.</summary>
        private static void ApagarComTentativas(string caminho)
        {
            Exception ultimo = null;
            for (int t = 0; t < 3; t++)
            {
                try
                {
                    if (!File.Exists(caminho)) return;
                    File.SetAttributes(caminho, FileAttributes.Normal);
                    File.Delete(caminho);
                    if (!File.Exists(caminho)) return;
                }
                catch (Exception ex) { ultimo = ex; }
                System.Threading.Thread.Sleep(150);
            }
            if (File.Exists(caminho))
                throw ultimo ?? new IOException(L("err_ainda_existe"));
        }

        /// <summary>Sobe a árvore apagando diretórios vazios, parando na raiz do jogo, em pastas de fábrica ou nos backups.</summary>
        private int LimparPastasVazias(string pasta, string raiz, bool silencioso = false)
        {
            int removidas = 0;
            while (!string.IsNullOrEmpty(pasta) &&
                   pasta.StartsWith(raiz + "\\", StringComparison.OrdinalIgnoreCase) &&
                   Directory.Exists(pasta))
            {
                string rel = pasta.Substring(raiz.Length + 1);
                string topo = rel.Split('\\')[0];
                bool ehTopoProtegido = !rel.Contains('\\') && PastasProtegidas.Contains(topo);
                if (topo.StartsWith(PastaBackupRaiz, StringComparison.OrdinalIgnoreCase) || ehTopoProtegido) break;
                if (Directory.EnumerateFileSystemEntries(pasta).Any()) break;

                try
                {
                    Directory.Delete(pasta);
                    if (!silencioso) Escrever(L("log_pasta_orfa", rel.Replace('\\', '/')), CorCiano);
                    removidas++;
                }
                catch (Exception ex) { if (!silencioso) Escrever(L("log_falha_pasta", rel, ex.Message), CorRosa); break; }
                pasta = Path.GetDirectoryName(pasta);
            }
            return removidas;
        }

        // =====================================================================================
        //  LIMPAR TODOS OS BACKUPS
        // =====================================================================================
        private async void LimparBackupsClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string raiz = RaizJogo();
            var itens = ListarBackups(raiz);
            if (itens.Count == 0)
            {
                Escrever(L("log_sem_backups"), CorAmarelo);
                RemoverPastaRaizBackupSeVazia(raiz);   // pasta Mod_Remover_Backup vazia também é apagada
                return;
            }

            SetOcupado(true);
            try
            {
                long total = await Task.Run(() => itens.Sum(x => TamanhoDoItem(x)));
                int nTotais = itens.Count(x => Path.GetFileName(x).StartsWith(PrefixoBackupTotal, StringComparison.OrdinalIgnoreCase));
                var r = MessageBox.Show((nTotais > 0 ? L("msg_aviso_total", nTotais) : "") + L("msg_conf_limpar", itens.Count, FormatarBytes(total)), L("cap_conf"),
                                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r == DialogResult.Yes) await Task.Run(() => ExecutarLimpezaBackups(raiz, itens));
            }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            SetOcupado(false);
        }

        /// <summary>Itens dentro de \Mod_Remover_Backup + pastas no formato antigo (Mod_Remover_Backup_*).</summary>
        private static List<string> ListarBackups(string raiz)
        {
            var itens = new List<string>();
            string pasta = Path.Combine(raiz, PastaBackupRaiz);
            if (Directory.Exists(pasta)) itens.AddRange(Directory.GetFileSystemEntries(pasta));
            itens.AddRange(Directory.GetDirectories(raiz, PastaBackupRaiz + "_*"));
            return itens;
        }

        private static long TamanhoDoItem(string caminho)
        {
            try
            {
                if (File.Exists(caminho)) return new FileInfo(caminho).Length;
                return Directory.EnumerateFiles(caminho, "*", SearchOption.AllDirectories)
                                .Sum(f => { try { return new FileInfo(f).Length; } catch { return 0L; } });
            }
            catch { return 0; }
        }

        private static string FormatarBytes(long bytes)
        {
            string[] un = { "B", "KB", "MB", "GB", "TB" };
            double v = bytes; int i = 0;
            while (v >= 1024 && i < un.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 ? "0" : "0.0") + " " + un[i];
        }

        /// <summary>Exclui arquivo ou pasta (removendo atributos somente-leitura antes).</summary>
        private static void ExcluirForcado(string caminho)
        {
            if (File.Exists(caminho)) { File.SetAttributes(caminho, FileAttributes.Normal); File.Delete(caminho); return; }
            foreach (var f in Directory.EnumerateFiles(caminho, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
            }
            Directory.Delete(caminho, true);
        }

        private void ExecutarLimpezaBackups(string raiz, List<string> itens)
        {
            Escrever("------------------------------------------------------------", CorCiano);
            Escrever(L("st_limpando_bks"), CorCiano);
            Status(L("st_limpando_bks"));
            Invoke(new Action(() => { progresso.Maximum = Math.Max(1, itens.Count); progresso.Value = 0; }));

            int ok = 0, falhas = 0, i = 0; long liberado = 0;
            foreach (var item in itens)
            {
                i++;
                long tam = TamanhoDoItem(item);
                try
                {
                    ExcluirForcado(item);
                    ok++; liberado += tam;
                    Escrever(L("log_bk_excluido", Path.GetFileName(item)));
                }
                catch (Exception ex)
                {
                    falhas++;
                    Escrever(L("log_falha", Path.GetFileName(item), ex.Message), CorRosa);
                }
                int v = i;
                BeginInvoke(new Action(() => progresso.Value = Math.Min(v, progresso.Maximum)));
            }
            Escrever(L("log_limpeza_ok", ok, FormatarBytes(liberado)), falhas == 0 ? CorLima : CorAmarelo);

            // Apaga a própria pasta Mod_Remover_Backup (só se ficou vazia, ou seja, se nenhuma exclusão falhou)
            RemoverPastaRaizBackupSeVazia(raiz);
            Status(L("st_concluido"));
        }

        /// <summary>Exclui a pasta &lt;jogo&gt;\Mod_Remover_Backup quando não restou nada dentro dela.</summary>
        private void RemoverPastaRaizBackupSeVazia(string raiz)
        {
            string pasta = Path.Combine(raiz, PastaBackupRaiz);
            try
            {
                if (!Directory.Exists(pasta)) return;
                if (Directory.EnumerateFileSystemEntries(pasta).Any()) return;   // ainda tem conteúdo: mantém
                Directory.Delete(pasta);
                Escrever(L("log_bk_raiz_excl", PastaBackupRaiz));
            }
            catch (Exception ex)
            {
                Escrever(L("log_falha", PastaBackupRaiz, ex.Message), CorRosa);
            }
        }

        // =====================================================================================
        //  INICIAR CYBERPUNK 2077
        // =====================================================================================
        private void IniciarJogoClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Process.GetProcessesByName("Cyberpunk2077").Length > 0)
            {
                Escrever(L("log_jogo_rodando"), CorAmarelo);
                return;
            }
            try
            {
                string exe = Path.Combine(RaizJogo(), "bin", "x64", "Cyberpunk2077.exe");
                Escrever(L("log_iniciando"), CorCiano);
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
            }
            catch (Exception ex) { Escrever(L("log_err_iniciar", ex.Message), CorRosa); }
        }

        // =====================================================================================
        //  HISTÓRICO DE MODS INSTALADOS (remoção com um clique, sem o arquivo original)
        //  Salvo em %AppData%\UnMod2077\mods_instalados.txt (um bloco [MOD] por mod).
        // =====================================================================================
        private class ModRegistro
        {
            public string Nome, Jogo;
            public DateTime Data = DateTime.Now;
            public List<string> Arquivos = new List<string>();   // caminhos relativos à pasta do jogo
        }

        private enum AcaoHistorico { Nada, Remover, Esquecer }

        private static readonly object TravaHistorico = new object();

        private static string ArquivoHistorico()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string novo = Path.Combine(appData, "UnMod2077", "mods_instalados.txt");
            try
            {
                // Migra o histórico da pasta antiga (nome de desenvolvimento "CK-z-MR"), se existir
                string antigo = Path.Combine(appData, "CK-z-MR", "mods_instalados.txt");
                if (!File.Exists(novo) && File.Exists(antigo))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(novo));
                    File.Copy(antigo, novo);
                }
            }
            catch { }
            return novo;
        }

        private static bool MesmaPasta(string a, string b) =>
            string.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        private static List<ModRegistro> CarregarHistorico(string caminho = null)
        {
            var lista = new List<ModRegistro>();
            try
            {
                string f = caminho ?? ArquivoHistorico();
                if (!File.Exists(f)) return lista;
                ModRegistro atual = null;
                foreach (var bruta in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string l = bruta.TrimEnd('\r');
                    if (l == "[MOD]") { atual = new ModRegistro(); lista.Add(atual); continue; }
                    if (atual == null) continue;
                    int i = l.IndexOf('=');
                    if (i <= 0) continue;
                    string chave = l.Substring(0, i), valor = l.Substring(i + 1);
                    switch (chave)
                    {
                        case "Nome": atual.Nome = valor; break;
                        case "Jogo": atual.Jogo = valor; break;
                        case "Arquivo": atual.Arquivos.Add(valor); break;
                        case "Data":
                            {
                                DateTime d;
                                if (DateTime.TryParseExact(valor, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                                    atual.Data = d;
                                break;
                            }
                    }
                }
            }
            catch { }
            return lista.Where(m => !string.IsNullOrEmpty(m.Nome) && !string.IsNullOrEmpty(m.Jogo) && m.Arquivos.Count > 0).ToList();
        }

        private static void SalvarHistorico(List<ModRegistro> todos, string caminho = null)
        {
            string f = caminho ?? ArquivoHistorico();
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            var sb = new StringBuilder();
            foreach (var m in todos)
            {
                sb.AppendLine("[MOD]");
                sb.AppendLine("Nome=" + m.Nome);
                sb.AppendLine("Jogo=" + m.Jogo);
                sb.AppendLine("Data=" + m.Data.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                foreach (var a in m.Arquivos) sb.AppendLine("Arquivo=" + a);
            }
            string tmp = f + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(f)) File.Delete(f);
            File.Move(tmp, f);
        }

        /// <summary>Registra (ou atualiza) um mod no histórico com os arquivos que estão realmente instalados no jogo.</summary>
        private void RegistrarNoHistorico(string raiz, ModInfo m)
        {
            var arquivos = m.Itens.Where(i => i.Instalado != null).Select(i => i.Rel)
                                  .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (arquivos.Count == 0) return;
            string nome = Path.GetFileNameWithoutExtension(m.Nome);
            try
            {
                lock (TravaHistorico)
                {
                    var todos = CarregarHistorico();
                    var existente = todos.FirstOrDefault(x => MesmaPasta(x.Jogo, raiz) &&
                                                              string.Equals(x.Nome, nome, StringComparison.OrdinalIgnoreCase));
                    if (existente != null && existente.Arquivos.Count == arquivos.Count) return;   // nada mudou
                    if (existente != null) todos.Remove(existente);
                    todos.Add(new ModRegistro { Nome = nome, Jogo = raiz, Data = DateTime.Now, Arquivos = arquivos });
                    SalvarHistorico(todos);
                }
            }
            catch (Exception ex) { Escrever(L("log_hist_erro", ex.Message), CorAmarelo); }
        }

        /// <summary>Tira do histórico os arquivos que já não existem no jogo e descarta mods sem nenhum arquivo.</summary>
        private void SincronizarHistorico(string raiz)
        {
            if (!PastaValida(raiz)) return;
            try
            {
                lock (TravaHistorico)
                {
                    var todos = CarregarHistorico();
                    bool mudou = false;
                    foreach (var m in todos.Where(x => MesmaPasta(x.Jogo, raiz)).ToList())
                    {
                        var restantes = m.Arquivos.Where(a => Resolver(raiz, a) != null).ToList();
                        if (restantes.Count == 0) { todos.Remove(m); mudou = true; }
                        else if (restantes.Count != m.Arquivos.Count) { m.Arquivos = restantes; mudou = true; }
                    }
                    if (mudou) SalvarHistorico(todos);
                }
            }
            catch (Exception ex) { Escrever(L("log_hist_erro", ex.Message), CorAmarelo); }
        }

        private async void HistoricoClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string raiz = RaizJogo();
            SincronizarHistorico(raiz);
            var itens = CarregarHistorico().Where(m => MesmaPasta(m.Jogo, raiz)).OrderByDescending(m => m.Data).ToList();

            AcaoHistorico acao;
            List<ModRegistro> sel;
            using (var dlg = new HistoricoForm(raiz, itens, temaEscuro))
            {
                dlg.ShowDialog(this);
                acao = dlg.Acao;
                sel = dlg.Selecionados;
            }
            if (acao == AcaoHistorico.Nada || sel == null || sel.Count == 0) return;

            if (acao == AcaoHistorico.Esquecer)
            {
                try
                {
                    lock (TravaHistorico)
                    {
                        var todos = CarregarHistorico();
                        todos.RemoveAll(x => MesmaPasta(x.Jogo, raiz) &&
                                             sel.Any(y => string.Equals(y.Nome, x.Nome, StringComparison.OrdinalIgnoreCase)));
                        SalvarHistorico(todos);
                    }
                    foreach (var m in sel) Escrever(L("log_hist_esquecido", m.Nome), CorCiano);
                }
                catch (Exception ex) { Escrever(L("log_hist_erro", ex.Message), CorAmarelo); }
                return;
            }

            // Remover: mesmo fluxo da remoção normal (confirmação, modo simulação, backup, verificação final)
            if (Process.GetProcessesByName("Cyberpunk2077").Length > 0)
            {
                MessageBox.Show(L("msg_aberto_rem"), L("cap_jogo_aberto"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var lista = new List<KeyValuePair<string, string>>();
            var donosHist = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in sel)
                foreach (var rel in m.Arquivos)
                {
                    string completo = Resolver(raiz, rel);
                    if (completo != null && vistos.Add(completo))
                    {
                        lista.Add(new KeyValuePair<string, string>(rel, completo));
                        donosHist[completo] = NomeDePasta(m.Nome);
                    }
                }
            if (lista.Count == 0) { Escrever(L("log_hist_sem_arq"), CorAmarelo); SincronizarHistorico(raiz); return; }

            bool simular = chkSimulacao.Checked;
            string msg = simular ? L("msg_conf_sim", lista.Count) : L("msg_conf_rem", lista.Count);
            if (MessageBox.Show(msg, L("cap_conf"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            Escrever(L("log_hist_removendo", sel.Count, string.Join(", ", sel.Select(m => m.Nome).ToArray())), CorCiano);
            SetOcupado(true);
            try { await Task.Run(() => Executar(raiz, lista, simular, donosHist)); }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            if (!simular) { alvos.Clear(); SincronizarHistorico(raiz); }
            SetOcupado(false);
        }

        /// <summary>Janela "Mods Instalados": lista o histórico e devolve a ação escolhida (remover ou esquecer).</summary>
        private class HistoricoForm : Form
        {
            private readonly string raiz;
            private readonly List<ModRegistro> itens;
            private readonly Dictionary<ModRegistro, int> presentes = new Dictionary<ModRegistro, int>();
            private readonly bool escuro;
            private readonly ListBox lista;
            private readonly HudButton btnRem, btnEsq, btnFechar;

            public AcaoHistorico Acao = AcaoHistorico.Nada;
            public List<ModRegistro> Selecionados = new List<ModRegistro>();

            public HistoricoForm(string raiz, List<ModRegistro> itens, bool escuro)
            {
                this.raiz = raiz; this.itens = itens; this.escuro = escuro;
                foreach (var m in itens) presentes[m] = m.Arquivos.Count(a => Resolver(raiz, a) != null);

                Text = L("hist_titulo");
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(740, 470);
                Font = new Font(Idiomas.FamiliaFonte(), 10f);
                BackColor = CorFundo; ForeColor = CorTexto;
                try
                {
                    if (File.Exists("icon.ico")) Icon = new Icon("icon.ico");
                    else { var embutido = Embutidos.CarregarIcone(); if (embutido != null) Icon = embutido; }
                }
                catch { }

                var card = new CaixaNeon
                {
                    Titulo = L("hist_titulo"),
                    Location = new Point(16, 16),
                    Size = new Size(708, 380),
                    BackColor = CorCaixa,
                    CorBorda = CorCiano,
                    CorTitulo = CorDestaque
                };

                lista = new ListBox
                {
                    Location = new Point(14, 38),
                    Size = new Size(680, 284),
                    BorderStyle = BorderStyle.None,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 30,
                    IntegralHeight = false,
                    SelectionMode = SelectionMode.MultiExtended,
                    BackColor = CorLog,
                    ForeColor = CorTexto
                };
                foreach (var m in itens) lista.Items.Add(m.Nome);
                lista.DrawItem += DesenharItem;
                lista.SelectedIndexChanged += (s, e) => AtualizarBotoes();
                lista.HandleCreated += (s, e) =>
                {
                    try { SetWindowTheme(lista.Handle, escuro ? "DarkMode_Explorer" : "Explorer", null); } catch { }
                };

                var lblDica = new Label
                {
                    Location = new Point(14, 330),
                    Size = new Size(680, 42),
                    Text = L("hist_dica"),
                    Font = new Font(Idiomas.FamiliaFonte(), 8.5f),
                    ForeColor = CorTexto
                };
                var lblVazio = new Label
                {
                    Location = new Point(14, 38),
                    Size = new Size(680, 284),
                    Text = L("hist_vazio"),
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = CorTexto,
                    BackColor = CorLog,
                    Visible = itens.Count == 0
                };
                card.Controls.AddRange(new Control[] { lista, lblVazio, lblDica });

                btnRem = new HudButton { Text = L("hist_remover"), Size = new Size(300, 40), Location = new Point(16, 410), Font = new Font(Idiomas.FamiliaFonte(), 9.5f, FontStyle.Bold) };
                btnEsq = new HudButton { Text = L("hist_esquecer"), Size = new Size(240, 40), Location = new Point(330, 410), Font = new Font(Idiomas.FamiliaFonte(), 9.5f, FontStyle.Bold) };
                btnFechar = new HudButton { Text = L("hist_fechar"), Size = new Size(140, 40), Location = new Point(584, 410), Font = new Font(Idiomas.FamiliaFonte(), 9.5f, FontStyle.Bold) };
                EstilizarBotao(btnRem, BtnDanger);
                EstilizarBotao(btnEsq, BtnAccent);
                EstilizarBotao(btnFechar, BtnInfo);
                btnRem.Click += (s, e) => Concluir(AcaoHistorico.Remover);
                btnEsq.Click += (s, e) => Concluir(AcaoHistorico.Esquecer);
                btnFechar.Click += (s, e) => Close();
                CancelButton = btnFechar;

                Controls.AddRange(new Control[] { card, btnRem, btnEsq, btnFechar });
                AtualizarBotoes();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { int v = escuro ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); } catch { }
            }

            private void AtualizarBotoes()
            {
                bool tem = lista.SelectedIndices.Count > 0;
                btnRem.Enabled = tem;
                btnEsq.Enabled = tem;
            }

            private void Concluir(AcaoHistorico acao)
            {
                var sel = lista.SelectedIndices.Cast<int>().Select(i => itens[i]).ToList();
                if (sel.Count == 0) return;
                if (acao == AcaoHistorico.Esquecer &&
                    MessageBox.Show(L("msg_hist_esquecer", sel.Count), L("cap_conf"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                Selecionados = sel;
                Acao = acao;
                Close();
            }

            private void DesenharItem(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= itens.Count) return;
                var m = itens[e.Index];
                bool sel = (e.State & DrawItemState.Selected) != 0;
                var g = e.Graphics;

                using (var b = new SolidBrush(sel ? Hud.Misturar(CorLog, CorDestaque, 0.20f) : CorLog)) g.FillRectangle(b, e.Bounds);
                if (sel) using (var b = new SolidBrush(CorDestaque)) g.FillRectangle(b, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);

                string direita = L("hist_arqs", presentes[m], m.Arquivos.Count) + "   " + m.Data.ToString("yyyy-MM-dd HH:mm");
                const int largDireita = 290;
                var rNome = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(10, e.Bounds.Width - largDireita - 24), e.Bounds.Height);
                var rDir = new Rectangle(e.Bounds.Right - largDireita - 8, e.Bounds.Y, largDireita, e.Bounds.Height);
                TextRenderer.DrawText(g, m.Nome, Font, rNome, sel ? CorDestaque : CorTexto,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, direita, Font, rDir, CorCiano,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(Color.FromArgb(40, CorCiano)))
                    g.DrawLine(pen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
        }

        // =====================================================================================
        //  BACKUP TOTAL: tira TODOS os mods do jogo (movendo-os para um backup) e devolve depois.
        //  Útil antes de atualizar o jogo, já que muitos mods quebram com as atualizações.
        // =====================================================================================
        private const string PrefixoBackupTotal = "TOTAL_";
        private const string ArquivoHistoricoTotal = "historico_total.txt";   // histórico de mods guardado dentro do backup total
        private const string MarcadorPorMod = "backup_por_mod.txt";               // indica que o backup tem uma pasta por mod   // histórico de mods guardado dentro do backup total

        // Pastas que só contêm mods (todo o conteúdo é movido) - segundo a documentação da comunidade de modding
        private static readonly string[] PastasDeMods =
        {
            @"archive\pc\mod", "mods", @"bin\x64\plugins", @"r6\scripts", @"r6\tweaks", @"r6\cache\modded", "red4ext"
        };

        // Arquivos soltos de frameworks/carregadores (Cyber Engine Tweaks, RED4ext, ASI loader)
        private static readonly string[] ArquivosDeMods =
        {
            @"bin\x64\version.dll", @"bin\x64\winmm.dll", @"bin\x64\global.ini", @"bin\x64\d3d11.dll", @"bin\x64\powrprof.dll"
        };

        private class ItemTotal { public string Rel, Completo, Categoria; public long Tamanho; }

        private static List<ItemTotal> EscanearMods(string raiz)
        {
            var itens = new List<ItemTotal>();
            foreach (var pasta in PastasDeMods)
            {
                string abs = Path.Combine(raiz, pasta);
                if (!Directory.Exists(abs)) continue;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(abs, "*", SearchOption.AllDirectories))
                    {
                        long tam = 0;
                        try { tam = new FileInfo(f).Length; } catch { }
                        itens.Add(new ItemTotal { Rel = f.Substring(raiz.Length + 1), Completo = f, Categoria = pasta, Tamanho = tam });
                    }
                }
                catch { }
            }
            foreach (var arq in ArquivosDeMods)
            {
                string abs = Path.Combine(raiz, arq);
                if (!File.Exists(abs)) continue;
                long tam = 0;
                try { tam = new FileInfo(abs).Length; } catch { }
                itens.Add(new ItemTotal { Rel = arq, Completo = abs, Categoria = @"bin\x64 (loaders)", Tamanho = tam });
            }
            return itens;
        }

        /// <summary>Arquivos de um backup, sem o log e o histórico que ficam na raiz do backup.</summary>
        private static List<string> ArquivosDoBackup(string pasta)
        {
            return Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories)
                .Where(f => !(string.Equals(Path.GetDirectoryName(f), pasta, StringComparison.OrdinalIgnoreCase) &&
                              (string.Equals(Path.GetFileName(f), "log_remocao.txt", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(Path.GetFileName(f), MarcadorPorMod, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(Path.GetFileName(f), ArquivoHistoricoTotal, StringComparison.OrdinalIgnoreCase))))
                .ToList();
        }

        private async void BackupTotalClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Process.GetProcessesByName("Cyberpunk2077").Length > 0)
            {
                MessageBox.Show(L("msg_aberto_rem"), L("cap_jogo_aberto"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string raiz = RaizJogo();
            bool simular = chkSimulacao.Checked;
            SetOcupado(true);
            try
            {
                Escrever("------------------------------------------------------------", CorCiano);
                Escrever(L("log_bk_total_ini"), CorCiano);
                var itens = await Task.Run(() => EscanearMods(raiz));
                if (itens.Count == 0) { Escrever(L("log_bk_total_nada"), CorAmarelo); return; }

                long total = itens.Sum(x => x.Tamanho);
                var cats = itens.GroupBy(x => x.Categoria)
                                .Select(g => new { Nome = g.Key, N = g.Count(), Bytes = g.Sum(x => x.Tamanho) }).ToList();
                foreach (var c in cats) Escrever(L("log_bk_total_cat", c.Nome, c.N, FormatarBytes(c.Bytes)), CorCiano);

                if (simular)   // simulação: só mostra o que seria movido
                {
                    foreach (var it in itens.Take(200)) Escrever(L("log_seria_mover", it.Rel.Replace('\\', '/')), CorAmarelo);
                    if (itens.Count > 200) Escrever(L("log_e_mais", itens.Count - 200), CorAmarelo);
                    Escrever(L("log_bk_total_sim", itens.Count, FormatarBytes(total)), CorAmarelo, false, true);
                    return;
                }

                string destino = Path.Combine(raiz, PastaBackupRaiz, PrefixoBackupTotal + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                string resumoCats = string.Join("\n", cats.Select(c => "  - " + c.Nome + ":  " + c.N + "  (" + FormatarBytes(c.Bytes) + ")").ToArray());
                if (MessageBox.Show(L("msg_conf_bk_total", itens.Count, FormatarBytes(total), destino, resumoCats), L("cap_conf"),
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

                await Task.Run(() => ExecutarBackupTotal(raiz, itens, destino));
            }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            finally { SetOcupado(false); }
        }

        /// <summary>MOVE cada arquivo de mod para o backup total (mesmo caminho relativo), limpa pastas vazias e confere o resultado.</summary>
        private void ExecutarBackupTotal(string raiz, List<ItemTotal> itens, string destino)
        {
            Escrever("------------------------------------------------------------", CorCiano);
            Directory.CreateDirectory(destino);
            Escrever(L("log_bk_criada", destino), CorCiano);

            // Quais arquivos pertencem a quais mods (pelo histórico): cada mod vira uma pasta com o nome do pacote
            var donos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var hist = CarregarHistorico().Where(m => MesmaPasta(m.Jogo, raiz)).ToList();
                foreach (var m in hist)
                    foreach (var a in m.Arquivos)
                        if (!donos.ContainsKey(a)) donos[a] = NomeDePasta(m.Nome);
                if (hist.Count > 0) SalvarHistorico(hist, Path.Combine(destino, ArquivoHistoricoTotal));
            }
            catch { }
            try { File.WriteAllText(Path.Combine(destino, MarcadorPorMod), "1"); } catch { }

            int ok = 0, falhas = 0, i = 0;
            long movidos = 0;
            var pastasAfetadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Invoke(new Action(() => { progresso.Maximum = Math.Max(1, itens.Count); progresso.Value = 0; }));

            foreach (var it in itens)
            {
                i++;
                if (i % 10 == 1 || i == itens.Count) Status(L("st_bk_total", i, itens.Count, Path.GetFileName(it.Completo)));
                try
                {
                    string modPasta;
                    if (!donos.TryGetValue(it.Rel, out modPasta))
                        modPasta = NomeDePasta(L("rs_sem_mod") + " " + it.Categoria.Replace('\\', '-'));
                    string dest = Path.Combine(destino, modPasta, it.Rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.SetAttributes(it.Completo, FileAttributes.Normal);
                    File.Move(it.Completo, dest);
                    if (File.Exists(it.Completo) || !File.Exists(dest)) throw new IOException(L("err_ainda_existe"));
                    ok++; movidos += it.Tamanho;
                    pastasAfetadas.Add(Path.GetDirectoryName(it.Completo));
                    if (i <= 200) Escrever(L("log_movido_total", it.Rel.Replace('\\', '/')), CorLima);
                }
                catch (Exception ex)
                {
                    falhas++;
                    Escrever(L("log_falha", it.Rel.Replace('\\', '/'), ex.Message), CorRosa);
                }
                if (i % 5 == 0 || i == itens.Count) { int v = i; BeginInvoke(new Action(() => progresso.Value = Math.Min(v, progresso.Maximum))); }
            }
            if (itens.Count > 200) Escrever(L("log_e_mais", itens.Count - 200), CorCiano);

            // Limpeza: pastas de mods que ficaram sem nenhum arquivo e pastas vazias acima delas
            Status(L("st_limpando"));
            foreach (var cat in PastasDeMods)
            {
                string abs = Path.Combine(raiz, cat);
                try
                {
                    if (Directory.Exists(abs) && !Directory.EnumerateFiles(abs, "*", SearchOption.AllDirectories).Any())
                    {
                        Directory.Delete(abs, true);
                        LimparPastasVazias(Path.GetDirectoryName(abs), raiz, true);
                    }
                }
                catch { }
            }
            foreach (var p in pastasAfetadas.OrderByDescending(x => x.Length)) LimparPastasVazias(p, raiz, true);

            int restantes = itens.Count(x => File.Exists(x.Completo));
            Escrever(L("log_verif_final", restantes, itens.Count), restantes == 0 ? CorLima : CorRosa, true, true);
            Escrever("------------------------------------------------------------", CorCiano);
            if (falhas == 0) Escrever(L("log_bk_total_ok", ok, FormatarBytes(movidos)), CorLima, false, true);
            else Escrever(L("log_bk_total_parcial", falhas), CorAmarelo, false, true);
            Escrever(L("log_bk_em", destino), CorCiano);
            Status(L("st_concluido"));

            try   // o log fica salvo dentro do backup (a restauração ignora este arquivo)
            {
                string texto = "";
                Invoke(new Action(() => texto = log.Text));
                File.WriteAllText(Path.Combine(destino, "log_remocao.txt"), texto);
            }
            catch { }
        }

        // =====================================================================================
        //  RESTAURAR DO BACKUP - escolhendo QUAIS mods voltam para o jogo
        //  Backups novos têm uma pasta por mod, com o nome do arquivo do mod (.zip/.rar/.7z) sem a extensão.
        // =====================================================================================
        private class ArquivoBackup { public string Origem, Rel; public long Tamanho; }

        private class GrupoBackup
        {
            public string Nome;
            public List<ArquivoBackup> Arquivos = new List<ArquivoBackup>();
            public long Bytes { get { return Arquivos.Sum(a => a.Tamanho); } }
        }

        private class BackupInfo
        {
            public string Pasta, Nome;
            public DateTime Data;
            public bool Total;
            public List<GrupoBackup> Grupos = new List<GrupoBackup>();
            public int Arquivos { get { return Grupos.Sum(g => g.Arquivos.Count); } }
            public long Bytes { get { return Grupos.Sum(g => g.Bytes); } }
        }

        /// <summary>Nome seguro para usar como pasta (sem caracteres inválidos, sem ponto/espaço no fim, tamanho limitado).</summary>
        private static string NomeDePasta(string nome)
        {
            nome = nome ?? "";
            foreach (char c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '_');
            nome = nome.Trim().TrimEnd('.');
            if (nome.Length > 100) nome = nome.Substring(0, 100).TrimEnd();
            return nome.Length == 0 ? "mod" : nome;
        }

        /// <summary>Como NomeDePasta, mas acrescenta " (2)", " (3)"... se já existir um mod com o mesmo nome na lista.</summary>
        private static string NomeUnicoDePasta(string nome, HashSet<string> usados)
        {
            string baseNome = NomeDePasta(nome);
            string candidato = baseNome;
            int n = 2;
            while (!usados.Add(candidato)) candidato = baseNome + " (" + (n++) + ")";
            return candidato;
        }

        /// <summary>Lê um backup e separa os arquivos por mod (pastas do backup novo; histórico guardado, nos antigos).</summary>
        private static BackupInfo LerBackup(string pasta)
        {
            string nome = Path.GetFileName(pasta);
            var b = new BackupInfo { Pasta = pasta, Nome = nome, Total = nome.StartsWith(PrefixoBackupTotal, StringComparison.OrdinalIgnoreCase) };

            string carimbo = nome;
            if (b.Total) carimbo = nome.Substring(PrefixoBackupTotal.Length);
            else if (nome.StartsWith(PastaBackupRaiz + "_", StringComparison.OrdinalIgnoreCase)) carimbo = nome.Substring(PastaBackupRaiz.Length + 1);
            DateTime data;
            b.Data = DateTime.TryParseExact(carimbo, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out data)
                     ? data : Directory.GetCreationTime(pasta);

            bool porMod = File.Exists(Path.Combine(pasta, MarcadorPorMod));
            var mapaAntigo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!porMod)   // backup antigo: tenta dar nome aos mods pela lista guardada no backup total
                foreach (var m in CarregarHistorico(Path.Combine(pasta, ArquivoHistoricoTotal)))
                    foreach (var a in m.Arquivos)
                        if (!mapaAntigo.ContainsKey(a)) mapaAntigo[a] = NomeDePasta(m.Nome);

            var grupos = new Dictionary<string, GrupoBackup>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in ArquivosDoBackup(pasta))
            {
                string relBackup = f.Substring(pasta.Length + 1);
                string mod, rel;
                if (porMod)
                {
                    int p = relBackup.IndexOf('\\');
                    if (p <= 0) continue;
                    mod = relBackup.Substring(0, p);
                    rel = relBackup.Substring(p + 1);
                }
                else
                {
                    rel = relBackup;
                    if (!mapaAntigo.TryGetValue(rel, out mod)) mod = L(b.Total ? "rs_sem_mod" : "rs_antigo");
                }
                GrupoBackup g;
                if (!grupos.TryGetValue(mod, out g)) { g = new GrupoBackup { Nome = mod }; grupos[mod] = g; }
                long tam = 0;
                try { tam = new FileInfo(f).Length; } catch { }
                g.Arquivos.Add(new ArquivoBackup { Origem = f, Rel = rel, Tamanho = tam });
            }
            b.Grupos = grupos.Values.OrderBy(x => x.Nome, StringComparer.OrdinalIgnoreCase).ToList();
            return b;
        }

        private async void RestaurarBackupClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Process.GetProcessesByName("Cyberpunk2077").Length > 0)
            {
                MessageBox.Show(L("msg_aberto_rest"), L("cap_jogo_aberto"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string raiz = RaizJogo();
            SetOcupado(true);
            try
            {
                var backups = await Task.Run(() => ListarBackups(raiz).Where(Directory.Exists).Select(LerBackup)
                                                   .Where(x => x.Arquivos > 0).OrderByDescending(x => x.Data).ToList());
                if (backups.Count == 0) { Escrever(L("log_sem_backups"), CorAmarelo); return; }

                BackupInfo escolhido;
                List<GrupoBackup> grupos;
                using (var dlg = new RestaurarForm(backups, temaEscuro))
                {
                    dlg.ShowDialog(this);
                    escolhido = dlg.BackupEscolhido;
                    grupos = dlg.Selecionados;
                }
                if (escolhido == null || grupos == null || grupos.Count == 0) return;

                var arquivos = grupos.SelectMany(g => g.Arquivos).ToList();
                int existentes = arquivos.Count(a => File.Exists(Path.Combine(raiz, a.Rel)));
                bool substituir = true;
                if (existentes == 0)
                {
                    if (MessageBox.Show(L("msg_conf_rest_mods", arquivos.Count, grupos.Count, escolhido.Nome), L("cap_conf"),
                                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                }
                else
                {
                    var r = MessageBox.Show(L("msg_rest_total_exist", existentes, arquivos.Count, escolhido.Nome), L("cap_conf"),
                                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (r == DialogResult.Cancel) return;
                    substituir = r == DialogResult.Yes;
                }

                await Task.Run(() => ExecutarRestauracaoMods(raiz, escolhido, grupos, substituir));
            }
            catch (Exception ex) { Escrever(L("log_fatal", ex.Message), CorRosa); }
            finally { SetOcupado(false); }
        }

        /// <summary>MOVE os mods escolhidos do backup de volta ao jogo, devolve-os ao histórico e apaga o backup se ele esvaziar.</summary>
        private void ExecutarRestauracaoMods(string raiz, BackupInfo backup, List<GrupoBackup> grupos, bool substituir)
        {
            Escrever("------------------------------------------------------------", CorCiano);
            Escrever(L("log_restaurando_bk", backup.Nome), CorCiano);

            int total = grupos.Sum(g => g.Arquivos.Count);
            int ok = 0, falhas = 0, ignorados = 0, i = 0;
            var restaurados = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var pastasOrigem = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Invoke(new Action(() => { progresso.Maximum = Math.Max(1, total); progresso.Value = 0; }));

            foreach (var g in grupos)
            {
                restaurados[g.Nome] = new List<string>();
                foreach (var a in g.Arquivos)
                {
                    i++;
                    string vis = a.Rel.Replace('\\', '/');
                    if (i % 10 == 1 || i == total) Status(L("st_restaurando", i, total, Path.GetFileName(a.Origem)));
                    try
                    {
                        string destino = Path.GetFullPath(Path.Combine(raiz, a.Rel));
                        if (!destino.StartsWith(raiz + "\\", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(L("err_destino"));

                        bool pular = false;
                        if (File.Exists(destino))
                        {
                            if (substituir) File.SetAttributes(destino, FileAttributes.Normal);
                            else pular = true;
                        }

                        if (pular)
                        {
                            ignorados++;
                            if (i <= 200) Escrever(L("log_ignorado_existe", vis), CorAmarelo);
                        }
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(destino));
                            File.Move(a.Origem, destino, substituir);
                            if (!File.Exists(destino) || File.Exists(a.Origem)) throw new IOException(L("err_ainda_existe"));
                            ok++;
                            restaurados[g.Nome].Add(a.Rel);
                            pastasOrigem.Add(Path.GetDirectoryName(a.Origem));
                            if (i <= 200) Escrever(L("log_restaurado", vis));
                        }
                    }
                    catch (Exception ex)
                    {
                        falhas++;
                        Escrever(L("log_falha", vis, ex.Message), CorRosa);
                    }
                    if (i % 5 == 0 || i == total) { int v = i; BeginInvoke(new Action(() => progresso.Value = Math.Min(v, progresso.Maximum))); }
                }
            }
            if (total > 200) Escrever(L("log_e_mais", total - 200), CorCiano);
            Escrever(L("log_resumo_rest", ok, falhas), falhas == 0 ? CorLima : CorAmarelo);

            // Os mods restaurados voltam ao histórico (com os arquivos que realmente voltaram)
            try
            {
                int devolvidos = 0;
                lock (TravaHistorico)
                {
                    var todos = CarregarHistorico();
                    foreach (var kv in restaurados)
                    {
                        if (kv.Value.Count == 0 || kv.Key.StartsWith("(")) continue;   // "(sem mod)..." não é um mod identificado
                        string nomeMod = kv.Key;
                        todos.RemoveAll(x => MesmaPasta(x.Jogo, raiz) && string.Equals(x.Nome, nomeMod, StringComparison.OrdinalIgnoreCase));
                        todos.Add(new ModRegistro
                        {
                            Nome = nomeMod,
                            Jogo = raiz,
                            Data = DateTime.Now,
                            Arquivos = kv.Value.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                        });
                        devolvidos++;
                    }
                    if (devolvidos > 0) SalvarHistorico(todos);
                }
                if (devolvidos > 0) Escrever(L("log_hist_devolvido", devolvidos), CorCiano);
            }
            catch { }

            // Limpa as pastas que ficaram vazias dentro do backup
            foreach (var p in pastasOrigem)
            {
                string d = p;
                while (!string.IsNullOrEmpty(d) && d.StartsWith(backup.Pasta + "\\", StringComparison.OrdinalIgnoreCase) &&
                       Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())
                {
                    try { Directory.Delete(d); } catch { break; }
                    d = Path.GetDirectoryName(d);
                }
            }
            int restantes = Directory.Exists(backup.Pasta) ? ArquivosDoBackup(backup.Pasta).Count : 0;

            if (falhas + ignorados > 0)
            {
                Escrever(L("log_rest_total_parcial", falhas + ignorados, backup.Pasta), CorAmarelo, false, true);
                Status(L("st_rest_incompleta"));
                return;
            }

            Escrever(L("log_rest_mods_ok", ok, grupos.Count), CorLima, false, true);
            Escrever(L("log_rest_total_aviso"), CorAmarelo);

            if (restantes > 0)   // sobraram mods que você não escolheu: o backup continua com eles
            {
                Escrever(L("log_bk_restante", restantes, backup.Pasta), CorCiano);
                Status(L("st_concluido"));
                return;
            }

            try
            {
                ExcluirForcado(backup.Pasta);
                Escrever(L("log_bk_excluido", backup.Nome), CorCiano);
                Status(L("st_concluido"));
            }
            catch (Exception ex)
            {
                Escrever(L("log_bk_nao_excl", ex.Message), CorAmarelo);
                Escrever(L("log_excl_manual", backup.Pasta), CorAmarelo);
                Status(L("st_rest_sem_limpar"));
            }
        }

        /// <summary>Janela para escolher o backup (à esquerda) e quais mods dele restaurar (à direita).</summary>
        private class RestaurarForm : Form
        {
            private readonly List<BackupInfo> backups;
            private readonly bool escuro;
            private readonly ListBox lstBackups, lstMods;
            private readonly HudButton btnRest, btnTudo, btnFechar;
            private List<GrupoBackup> gruposAtuais = new List<GrupoBackup>();

            public BackupInfo BackupEscolhido;
            public List<GrupoBackup> Selecionados;

            public RestaurarForm(List<BackupInfo> backups, bool escuro)
            {
                this.backups = backups; this.escuro = escuro;

                Text = L("rs_titulo");
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(900, 560);
                Font = new Font(Idiomas.FamiliaFonte(), 10f);
                BackColor = CorFundo; ForeColor = CorTexto;
                try
                {
                    if (File.Exists("icon.ico")) Icon = new Icon("icon.ico");
                    else { var embutido = Embutidos.CarregarIcone(); if (embutido != null) Icon = embutido; }
                }
                catch { }

                var cardB = new CaixaNeon
                {
                    Titulo = L("rs_backups"),
                    Location = new Point(16, 16),
                    Size = new Size(330, 436),
                    BackColor = CorCaixa,
                    CorBorda = CorCiano,
                    CorTitulo = CorDestaque
                };
                lstBackups = new ListBox
                {
                    Location = new Point(14, 38),
                    Size = new Size(302, 384),
                    BorderStyle = BorderStyle.None,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 48,
                    IntegralHeight = false,
                    SelectionMode = SelectionMode.One,
                    BackColor = CorLog,
                    ForeColor = CorTexto
                };
                foreach (var bk in backups) lstBackups.Items.Add(bk.Nome);
                lstBackups.DrawItem += DesenharBackup;
                lstBackups.SelectedIndexChanged += (s, e) => TrocarBackup();
                lstBackups.HandleCreated += (s, e) => { try { SetWindowTheme(lstBackups.Handle, escuro ? "DarkMode_Explorer" : "Explorer", null); } catch { } };
                cardB.Controls.Add(lstBackups);

                var cardM = new CaixaNeon
                {
                    Titulo = L("rs_mods"),
                    Location = new Point(360, 16),
                    Size = new Size(524, 436),
                    BackColor = CorCaixa,
                    CorBorda = CorCiano,
                    CorTitulo = CorDestaque
                };
                lstMods = new ListBox
                {
                    Location = new Point(14, 38),
                    Size = new Size(496, 336),
                    BorderStyle = BorderStyle.None,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = 30,
                    IntegralHeight = false,
                    SelectionMode = SelectionMode.MultiExtended,
                    BackColor = CorLog,
                    ForeColor = CorTexto
                };
                lstMods.DrawItem += DesenharMod;
                lstMods.SelectedIndexChanged += (s, e) => AtualizarBotoes();
                lstMods.HandleCreated += (s, e) => { try { SetWindowTheme(lstMods.Handle, escuro ? "DarkMode_Explorer" : "Explorer", null); } catch { } };
                var lblDica = new Label
                {
                    Location = new Point(14, 380),
                    Size = new Size(496, 48),
                    Text = L("rs_dica"),
                    Font = new Font(Idiomas.FamiliaFonte(), 8.5f),
                    ForeColor = CorTexto
                };
                cardM.Controls.AddRange(new Control[] { lstMods, lblDica });

                var fonteBotao = new Font(Idiomas.FamiliaFonte(), 9.5f, FontStyle.Bold);
                btnRest = new HudButton { Text = L("rs_restaurar"), Size = new Size(420, 40), Location = new Point(16, 468), Font = fonteBotao };
                btnTudo = new HudButton { Text = L("rs_tudo"), Size = new Size(200, 40), Location = new Point(452, 468), Font = fonteBotao };
                btnFechar = new HudButton { Text = L("hist_fechar"), Size = new Size(216, 40), Location = new Point(668, 468), Font = fonteBotao };
                EstilizarBotao(btnRest, BtnGo);
                EstilizarBotao(btnTudo, BtnInfo);
                EstilizarBotao(btnFechar, BtnAccent);
                btnRest.Click += (s, e) => Confirmar();
                btnTudo.Click += (s, e) => { for (int k = 0; k < lstMods.Items.Count; k++) lstMods.SetSelected(k, true); };
                btnFechar.Click += (s, e) => Close();
                CancelButton = btnFechar;

                Controls.AddRange(new Control[] { cardB, cardM, btnRest, btnTudo, btnFechar });
                if (backups.Count > 0) lstBackups.SelectedIndex = 0;
                AtualizarBotoes();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { int v = escuro ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); } catch { }
            }

            private void TrocarBackup()
            {
                lstMods.Items.Clear();
                gruposAtuais = lstBackups.SelectedIndex >= 0 ? backups[lstBackups.SelectedIndex].Grupos : new List<GrupoBackup>();
                foreach (var g in gruposAtuais) lstMods.Items.Add(g.Nome);
                AtualizarBotoes();
            }

            private void AtualizarBotoes()
            {
                btnRest.Enabled = lstMods.SelectedIndices.Count > 0;
                btnTudo.Enabled = lstMods.Items.Count > 0;
            }

            private void Confirmar()
            {
                if (lstBackups.SelectedIndex < 0 || lstMods.SelectedIndices.Count == 0) return;
                BackupEscolhido = backups[lstBackups.SelectedIndex];
                Selecionados = lstMods.SelectedIndices.Cast<int>().Select(k => gruposAtuais[k]).ToList();
                Close();
            }

            private void DesenharBackup(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= backups.Count) return;
                var bk = backups[e.Index];
                bool sel = (e.State & DrawItemState.Selected) != 0;
                var g = e.Graphics;

                using (var br = new SolidBrush(sel ? Hud.Misturar(CorLog, CorDestaque, 0.20f) : CorLog)) g.FillRectangle(br, e.Bounds);
                if (sel) using (var br = new SolidBrush(CorDestaque)) g.FillRectangle(br, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);

                var linha1 = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 4, Math.Max(10, e.Bounds.Width - 24), 20);
                TextRenderer.DrawText(g, bk.Data.ToString("yyyy-MM-dd  HH:mm"), Font, linha1, sel ? CorDestaque : CorTexto,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, L(bk.Total ? "rs_tipo_total" : "rs_tipo_rem"), Font, linha1, bk.Total ? CorAmarelo : CorRosa,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var pequena = new Font(Font.FontFamily, 8.5f))
                    TextRenderer.DrawText(g, L("rs_info_bk", bk.Grupos.Count, bk.Arquivos, FormatarBytes(bk.Bytes)), pequena,
                        new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 26, Math.Max(10, e.Bounds.Width - 24), 18), CorCiano,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(Color.FromArgb(40, CorCiano)))
                    g.DrawLine(pen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            private void DesenharMod(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= gruposAtuais.Count) return;
                var gr = gruposAtuais[e.Index];
                bool sel = (e.State & DrawItemState.Selected) != 0;
                var g = e.Graphics;

                using (var br = new SolidBrush(sel ? Hud.Misturar(CorLog, CorDestaque, 0.20f) : CorLog)) g.FillRectangle(br, e.Bounds);
                if (sel) using (var br = new SolidBrush(CorDestaque)) g.FillRectangle(br, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);

                const int largDireita = 190;
                var rNome = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(10, e.Bounds.Width - largDireita - 24), e.Bounds.Height);
                var rDir = new Rectangle(e.Bounds.Right - largDireita - 8, e.Bounds.Y, largDireita, e.Bounds.Height);
                TextRenderer.DrawText(g, gr.Nome, Font, rNome, sel ? CorDestaque : CorTexto,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, L("bt_linha", gr.Arquivos.Count, FormatarBytes(gr.Bytes)), Font, rDir, CorCiano,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(Color.FromArgb(40, CorCiano)))
                    g.DrawLine(pen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
        }

        // =====================================================================================
        //  VERIFICAR ARQUIVOS DO JOGO (Steam) e janela SOBRE
        // =====================================================================================
        private void VerificarSteamClick(object s, EventArgs e)
        {
            if (!PastaValida(txtJogo.Text))
            {
                Escrever(L("log_err_pasta"), CorRosa);
                MessageBox.Show(L("msg_def_pasta"), L("cap_pasta_jogo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Só instalações da Steam (pasta ...\steamapps\...) podem usar o atalho
            bool ehSteam = RaizJogo().IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!ehSteam)
            {
                MessageBox.Show(L("msg_verif_outra_loja"), L("cap_conf"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (MessageBox.Show(L("msg_verif_steam"), L("cap_conf"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                // steam://validate/<AppID> pede à Steam para verificar os arquivos locais do jogo
                Process.Start(new ProcessStartInfo("steam://validate/" + IdSteam) { UseShellExecute = true });
                Escrever(L("log_verif_steam_ok"), CorCiano);
            }
            catch (Exception ex) { Escrever(L("log_err_steam", ex.Message), CorRosa); }
        }

        private void MostrarSobre()
        {
            using (var f = new SobreForm(temaEscuro)) f.ShowDialog(this);
        }

        /// <summary>Janela "Sobre": versão, especificações HUD, créditos, licenças e acesso rápido aos dados.</summary>
        private class SobreForm : Form
        {
            private readonly bool escuro;

            public SobreForm(bool escuro)
            {
                this.escuro = escuro;
                string familia = Idiomas.FamiliaFonte();

                Text = L("sb_titulo");
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(660, 620);
                Font = new Font(familia, 10f);
                BackColor = CorFundo; ForeColor = CorTexto;
                try
                {
                    if (File.Exists("icon.ico")) Icon = new Icon("icon.ico");
                    else { var embutido = Embutidos.CarregarIcone(); if (embutido != null) Icon = embutido; }
                }
                catch { }

                var card = new CaixaNeon
                {
                    Titulo = "UnMod 2077 // SYSTEM INFO",
                    Location = new Point(16, 16),
                    Size = new Size(628, 530),
                    BackColor = CorCaixa,
                    CorBorda = CorBordaCard,
                    CorTitulo = CorDestaque
                };

                card.Paint += (s, e) =>
                {
                    using (var pen = new Pen(Color.FromArgb(55, CorBordaCard), 1f))
                    using (var br = new SolidBrush(CorDestaque))
                    {
                        foreach (int yDiv in new[] { 122, 192, 316, 372, 462 })
                        {
                            e.Graphics.FillRectangle(br, 18, yDiv - 2, 3, 5);
                            e.Graphics.DrawLine(pen, 26, yDiv, card.Width - 18, yDiv);
                        }
                    }
                };

                var logoImg = Embutidos.CarregarLogo();
                if (logoImg != null)
                    card.Controls.Add(new PictureBox { Image = logoImg, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(20, 38), Size = new Size(74, 74), BackColor = Color.Transparent });

                card.Controls.Add(new Label { Text = "UnMod 2077", AutoSize = true, Location = new Point(106, 36), Font = new Font(familia, 20f, FontStyle.Bold), ForeColor = CorDestaque });
                card.Controls.Add(new Label { Text = L("sb_versao", VersaoPrograma) + "   |   .ZIP  ·  .RAR  ·  .7Z   |   OFFLINE", AutoSize = true, Location = new Point(108, 76), Font = new Font(familia, 9f, FontStyle.Bold), ForeColor = CorCiano });

                Func<string, int, int, Font, Color, Label> texto = (t, y, h, fonte, cor) =>
                    new Label { Text = t, Location = new Point(18, y), Size = new Size(592, h), Font = fonte, ForeColor = cor };
                var normal = new Font(familia, 9.5f);
                var pequena = new Font(familia, 8.8f);

                card.Controls.Add(texto(L("sb_desc"), 132, 54, normal, CorTexto));
                card.Controls.Add(texto(L("sb_creditos"), 202, 108, normal, CorTexto));
                card.Controls.Add(texto(L("sb_terceiros"), 326, 40, pequena, CorCiano));
                card.Controls.Add(texto(L("sb_aviso"), 382, 74, pequena, CorTexto));

                string pastaDados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UnMod2077");
                var campoDados = new CampoHud
                {
                    Text = L("sb_dados", pastaDados),
                    Location = new Point(18, 476),
                    Size = new Size(492, 34),
                    Font = new Font(familia, 8.5f),
                    BackColor = CorPainel,
                    ForeColor = CorCiano,
                    CorBorda = CorBordaCard,
                    CorMarca = CorDestaque
                };
                var btnPastaDados = new HudButton
                {
                    Text = "📂",
                    Location = new Point(518, 476),
                    Size = new Size(92, 34),
                    Font = new Font("Segoe UI Emoji", 11f)
                };
                EstilizarBotao(btnPastaDados, BtnInfo);
                btnPastaDados.Click += (s, e) =>
                {
                    try
                    {
                        Directory.CreateDirectory(pastaDados);
                        Process.Start(new ProcessStartInfo(pastaDados) { UseShellExecute = true });
                    }
                    catch { }
                };

                card.Controls.Add(campoDados);
                card.Controls.Add(btnPastaDados);
                Controls.Add(card);

                var fonteBotao = new Font(familia, 9.5f, FontStyle.Bold);
                int x = 16;
                if (UrlGitHub.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    var b = new HudButton { Text = "GITHUB", Size = new Size(160, 40), Location = new Point(x, 562), Font = fonteBotao };
                    EstilizarBotao(b, BtnInfo);
                    b.Click += (s, e) => AbrirLink(UrlGitHub);
                    Controls.Add(b); x += 172;
                }
                if (UrlNexus.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    var b = new HudButton { Text = "NEXUS MODS", Size = new Size(160, 40), Location = new Point(x, 562), Font = fonteBotao };
                    EstilizarBotao(b, BtnAccent);
                    b.Click += (s, e) => AbrirLink(UrlNexus);
                    Controls.Add(b);
                }
                var fechar = new HudButton { Text = L("hist_fechar"), Size = new Size(160, 40), Location = new Point(484, 562), Font = fonteBotao };
                EstilizarBotao(fechar, BtnInfo);
                fechar.Click += (s, e) => Close();
                CancelButton = fechar;
                Controls.Add(fechar);
            }

            private static void AbrirLink(string url)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { int v = escuro ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); } catch { }
            }
        }

        // =====================================================================================
        //  Estado dos botões
        // =====================================================================================
        private void SetOcupado(bool ocupado)
        {
            emExecucao = ocupado;
            foreach (Control c in new Control[] { btnDetectar, btnPasta, btnZip, btnVerificar, btnRemover, btnRestaurar, btnIniciar, btnLimparBk, btnHistorico, btnBackupTotal, btnLimparSel, btnVerifSteam, chkSimulacao })
                c.Enabled = !ocupado;
            if (!ocupado) AtualizarBotoes();
        }

        private void AtualizarBotoes()
        {
            bool jogoOk = PastaValida(txtJogo.Text);
            btnRemover.Enabled = !emExecucao && jogoOk && alvos.Count > 0;
            btnIniciar.Enabled = !emExecucao && jogoOk;
            btnLimparBk.Enabled = !emExecucao && jogoOk;
            btnHistorico.Enabled = !emExecucao && jogoOk;
            btnBackupTotal.Enabled = !emExecucao && jogoOk;
            btnVerifSteam.Enabled = !emExecucao && jogoOk;
            btnLimparSel.Enabled = !emExecucao && zips.Count > 0;
        }
        private static string ArquivoConfig() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UnMod2077", "config.txt");

        private int cfgLargura, cfgAltura;
        private bool cfgMaximizado;

        private void CarregarConfig()
        {
            try
            {
                string f = ArquivoConfig();
                if (!File.Exists(f)) return;
                foreach (var linha in File.ReadAllLines(f, Encoding.UTF8))
                {
                    int i = linha.IndexOf('=');
                    if (i <= 0) continue;
                    string k = linha.Substring(0, i), v = linha.Substring(i + 1);
                    if (k == "Idioma" && int.TryParse(v, out int id) && id >= 0 && id < Idiomas.Nomes.Length) Idiomas.Atual = id;
                    else if (k == "TemaEscuro" && bool.TryParse(v, out bool esc)) temaEscuro = esc;
                    else if (k == "Simulacao" && bool.TryParse(v, out bool sim)) chkSimulacao.Checked = sim;
                    else if (k == "Largura" && int.TryParse(v, out int lw)) cfgLargura = lw;
                    else if (k == "Altura" && int.TryParse(v, out int lh)) cfgAltura = lh;
                    else if (k == "Maximizado" && bool.TryParse(v, out bool m)) cfgMaximizado = m;
                }
            }
            catch { }
        }

        private void AplicarJanelaSalva()
        {
            if (cfgLargura > 200 && cfgAltura > 200)
            {
                StartPosition = FormStartPosition.Manual;
                Size = new Size(cfgLargura, cfgAltura);
                CenterToScreen();
            }
            if (cfgMaximizado) WindowState = FormWindowState.Maximized;
            Reposicionar();
        }

        private void SalvarConfig()
        {
            try
            {
                string f = ArquivoConfig();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                bool max = WindowState == FormWindowState.Maximized;
                Size tam = (WindowState == FormWindowState.Normal || RestoreBounds.Width <= 200) ? Size : RestoreBounds.Size;
                var linhas = new[]
                {
                    "Idioma=" + Idiomas.Atual,
                    "TemaEscuro=" + temaEscuro,
                    "Simulacao=" + chkSimulacao.Checked,
                    "Largura=" + tam.Width,
                    "Altura=" + tam.Height,
                    "Maximizado=" + max
                };
                File.WriteAllLines(f, linhas, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}