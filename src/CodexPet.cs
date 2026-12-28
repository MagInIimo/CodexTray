using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodexTray
{
    public sealed class CodexPetInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ImageSource Icon { get; set; }
        public bool IsCustomImage { get; set; }
    }

    // Local, read-only discovery. No bundled artwork, downloads, credentials, or selection changes.
    // User-selected artwork is a private local, normalized PNG. No original file
    // name, source path or image metadata is retained, and the file is never bundled.
    internal static class CustomPortrait
    {
        private const int MaxBytes = 16 * 1024 * 1024;
        private const int MaxDimension = 4096;
        private static readonly object Sync = new object();
        private static DateTime _stamp;
        private static long _size;
        private static CodexPetInfo _cached;
        private static string LocalPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexTray", "fallback-portrait.png"); }
        }

        internal static bool HasSavedImage { get { return File.Exists(LocalPath); } }
        internal static CodexPetInfo WithFallback(CodexPetInfo selected)
        {
            if (selected != null && selected.Icon != null) return selected;
            lock (Sync)
            {
                try
                {
                    var file = new FileInfo(LocalPath);
                    if (!file.Exists) { _cached = null; return selected; }
                    if (_cached != null && file.LastWriteTimeUtc == _stamp && file.Length == _size) return _cached;
                    _stamp = file.LastWriteTimeUtc;
                    _size = file.Length;
                    _cached = FallbackFrom(selected, LocalPath);
                    if (_cached != null && !_cached.IsCustomImage) _cached = null;
                }
                catch { _cached = null; }
                return _cached ?? selected;
            }
        }

        internal static CodexPetInfo FallbackFrom(CodexPetInfo selected, string path)
        {
            if (selected != null && selected.Icon != null) return selected;
            BitmapSource image = Load(path);
            return image == null ? selected : new CodexPetInfo { IsCustomImage = true, Icon = image };
        }

        private static bool IsLocal(string path)
        {
            string full = Path.GetFullPath(path);
            if (full.StartsWith("\\\\", StringComparison.Ordinal)) return false;
            var drive = new DriveInfo(Path.GetPathRoot(full));
            if (drive.DriveType == DriveType.Network || drive.DriveType == DriveType.NoRootDirectory) return false;
            return (File.GetAttributes(full) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) == 0;
        }

        private static int Big16(byte[] b, int i) { return b[i] << 8 | b[i+1]; }
        private static long Big32(byte[] b, int i) { return (long)b[i] << 24 | (long)b[i+1] << 16 | (long)b[i+2] << 8 | b[i+3]; }
        private static long Little32(byte[] b, int i) { return (long)b[i] | (long)b[i+1] << 8 | (long)b[i+2] << 16 | (long)b[i+3] << 24; }
        private static int Little24(byte[] b, int i) { return b[i] | b[i+1] << 8 | b[i+2] << 16; }
        private static bool Tag(byte[] b, int i, string s)
        {
            if (i < 0 || i > b.Length - s.Length) return false;
            for (int j = 0; j < s.Length; j++) if (b[i+j] != s[j]) return false;
            return true;
        }

        // Inspect dimensions BEFORE loading through a WIC decoder. Limit compressed
        // bytes and decoded dimensions, and do not accept arbitrary WIC formats.
        private static bool Header(byte[] b, out int w, out int h)
        {
            w = h = 0;
            long width = 0, height = 0;
            if (b.Length >= 33 && b[0] == 137 && Tag(b,1,"PNG") && b[4]==13 && b[5]==10 &&
                b[6]==26 && b[7]==10 && Big32(b,8)==13 && Tag(b,12,"IHDR"))
            {
                width = Big32(b,16); height = Big32(b,20);
            }
            else if (b.Length >= 4 && b[0] == 255 && b[1] == 216)
            {
                int i = 2;
                while (i < b.Length - 3)
                {
                    if (b[i++] != 255) return false;
                    while (i < b.Length && b[i] == 255) i++;
                    if (i >= b.Length) return false;
                    int marker = b[i++];
                    if (marker == 0xd9 || marker == 0xda || marker == 0 || i+2>b.Length) return false;
                    if (marker == 1 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                    int length = Big16(b,i);
                    if (length < 2 || length > b.Length-i) return false;
                    if ((marker >= 0xc0 && marker <= 0xcf) && marker != 0xc4 && marker != 0xc8 && marker != 0xcc)
                    {
                        if(length < 8) return false;
                        height = Big16(b,i+3); width = Big16(b,i+5);
                        break;
                    }
                    i += length;
                }
            }
            else if (b.Length >= 25 && Tag(b,0,"RIFF") && Tag(b,8,"WEBP") && Little32(b,4)+8==b.Length)
            {
                long len = Little32(b,16);
                if (len > b.Length - 20) return false;
                if (Tag(b,12,"VP8X") && len >= 10 && (b[20] & 2)==0)
                {
                    width=1+Little24(b,24); height=1+Little24(b,27);
                }
                else if (Tag(b,12,"VP8L") && len >= 5 && b[20] == 0x2f)
                {
                    long bits=Little32(b,21);
                    width=1+(bits&0x3fff); height=1+((bits>>14)&0x3fff);
                }
                else if (Tag(b,12,"VP8 ") && len>=10 && b[23]==0x9d && b[24]==1 && b[25]==0x2a)
                {
                    width=(b[26]|b[27]<<8)&0x3fff; height=(b[28]|b[29]<<8)&0x3fff;
                }
            }
            if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension) return false;
            w=(int)width; h=(int)height; return true;
        }

        internal static BitmapSource Load(string path)
        {
            try
            {
                if (!IsLocal(path)) return null;
                byte[] data;
                using (var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                {
                    if (file.Length < 4 || file.Length > MaxBytes) return null;
                    data = new byte[(int)file.Length];
                    for (int pos=0; pos<data.Length;)
                    {
                        int read=file.Read(data,pos,data.Length-pos);
                        if(read<=0) return null;
                        pos+=read;
                    }
                    if(file.ReadByte()!=-1) return null;
                }
                int w,h;
                if (!Header(data,out w,out h)) return null;
                using (var stream = new MemoryStream(data,false))
                {
                    BitmapFrame frame=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                    if (frame.PixelWidth!=w || frame.PixelHeight!=h) return null;
                    int edge=Math.Min(w,h);
                    BitmapSource crop=new CroppedBitmap(frame,new Int32Rect((w-edge)/2,(h-edge)/2,edge,edge));
                    if(edge>256) crop=new TransformedBitmap(crop,new ScaleTransform(256.0/edge,256.0/edge));
                    var pixels=new FormatConvertedBitmap(crop,PixelFormats.Bgra32,null,0);
                    int stride=pixels.PixelWidth*4;
                    var raw=new byte[stride*pixels.PixelHeight];
                    pixels.CopyPixels(raw,stride,0);
                    // Copy only pixels to a fresh bitmap: strips EXIF, comments, location,
                    // file names and other metadata before local storage.
                    BitmapSource clean=BitmapSource.Create(pixels.PixelWidth,pixels.PixelHeight,96,96,PixelFormats.Bgra32,null,raw,stride);
                    clean.Freeze(); return clean;
                }
            }
            catch { return null; }
        }

        internal static bool Import(string source,string destination)
        {
            BitmapSource image=Load(source);
            if(image==null) return false;
            string temp=null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image)); encoder.Save(file);
                }
                if(File.Exists(destination)) File.Replace(temp,destination,null);
                else File.Move(temp,destination);
                return true;
            }
            catch { return false; }
            finally { if(temp!=null) try { File.Delete(temp); } catch { } }
        }

        internal static bool Clear(string path)
        {
            try { File.Delete(path); return true; } catch(DirectoryNotFoundException) { return true; } catch { return false; }
        }

        internal static bool Choose(Window owner)
        {
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title=Loc.T("Картинка без питомца","Image without a pet","Зображення без улюбленця"),
                Filter=Loc.T("Изображения","Images","Зображення")+" (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
                CheckFileExists=true,Multiselect=false, RestoreDirectory=true
            };
            if(dialog.ShowDialog(owner)!=true) return false;
            lock(Sync)
            {
                if(Import(dialog.FileName,LocalPath)) { _cached=null; return true; }
            }
            MessageBox.Show(owner,Loc.T("Не удалось сохранить картинку. Выберите локальный PNG, JPEG или поддерживаемый WebP до 16 МБ и 4096 × 4096 пикселей.",
                "Could not save the image. Choose a local PNG, JPEG or supported WebP up to 16 MB and 4096 × 4096 pixels.",
                "Не вдалося зберегти зображення. Виберіть локальний PNG, JPEG або підтримуваний WebP до 16 МБ і 4096 × 4096 пікселів."),
                "CodexTray",MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }

        internal static bool Reset(Window owner)
        {
            lock(Sync) { if(Clear(LocalPath)) { _cached=null; return true; } }
            MessageBox.Show(owner,Loc.T("Не удалось сбросить картинку.","Could not reset the image.","Не вдалося скинути зображення."),
                "CodexTray",MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }
    }

    public static class CodexPet
    {
        private const string SelectionKey = "last-observed-cloud-pet-selection-v1";
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, string> Names =
            new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "codex", "Codex" }, { "seedy", "Seedy" }, { "bsod", "BSOD" },
            { "dewey", "Dewey" }, { "fireball", "Fireball" }, { "hoots", "Hoots" },
            { "null-signal", "Null Signal" }, { "rocky", "Rocky" }, { "stacky", "Stacky" }
        };

        private static DateTime _nextProbeUtc;
        private static DateTime _lastArtworkStamp;
        private static string _lastArchivePath;
        private static string _lastId;
        private static CodexPetInfo _cached;

        public static CodexPetInfo GetCurrent()
        {
            lock (Sync)
            {
                if (DateTime.UtcNow < _nextProbeUtc) return _cached;
                _nextProbeUtc = DateTime.UtcNow.AddSeconds(5);
                try
                {
                    string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                    _lastId = ResolveSelection(home);
                    if (_lastId == null)
                    {
                        _cached = null;
                        return null;
                    }

                    // Resolve from the installed package rather than guessing a package version.
                    string archive = _lastArchivePath;
                    if (string.IsNullOrEmpty(archive) || !File.Exists(archive))
                    {
                        string executable = CodexMonitor.FindBundledCodexExe();
                        archive = string.IsNullOrEmpty(executable) ? null :
                            Path.Combine(Path.GetDirectoryName(executable), "webview.asar");
                    }
                    DateTime artStamp = !string.IsNullOrEmpty(archive) && File.Exists(archive)
                        ? File.GetLastWriteTimeUtc(archive) : DateTime.MinValue;
                    if (_cached != null && _cached.Id == _lastId && _lastArchivePath == archive &&
                        _lastArtworkStamp == artStamp) return _cached;
                    _lastArchivePath = archive;
                    _lastArtworkStamp = artStamp;
                    ImageSource icon = ReadIcon(archive, _lastId);
                    _cached = new CodexPetInfo { Id = _lastId, Name = Names[_lastId], Icon = icon };
                    return _cached;
                }
                catch { _cached = null; return null; }
            }
        }

        // The desktop's "None" card changes pet visibility, not the remembered pet ID.
        // Read both local preferences before ever using a last-observed cloud selection.
        internal static string ResolveSelection(string codexHome)
        {
            try
            {
                string path = Path.Combine(codexHome, "config.toml");
                string id;
                bool hasId, visible;
                try
                {
                    if (!DesktopSelection(path, out hasId, out visible, out id)) return null;
                }
                catch (FileNotFoundException) { hasId = false; visible = true; id = null; }
                catch (DirectoryNotFoundException) { return null; }
                if (!visible) return null;
                if (hasId) return id != null && Names.ContainsKey(id) ? id : null;
                // Never resurrect migrated JSON if the active-owner database exists but
                // is unreadable or ambiguous. Keep the two fallbacks for older clients.
                string database = Path.Combine(codexHome, ".codex-global-state.sqlite");
                if (File.Exists(database)) return ReadDatabaseSelection(database);
                return ReadSelection(Path.Combine(codexHome, ".codex-global-state.json"));
            }
            catch { return null; }
        }

        private static string SimpleToken(string value)
        {
            value = value.Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') &&
                value[value.Length - 1] == value[0]) return value.Substring(1, value.Length - 2);
            return value;
        }

        // A bounded projection of the two flat desktop keys, not a general TOML decoder.
        // Do not mistake lines in another table, an array or a multiline string for keys.
        private static bool DesktopSelection(string path, out bool hasId, out bool visible, out string id)
        {
            hasId = false; visible = true; id = null; // Official desktop visibility default.
            byte[] data;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = file.Length;
                if (length > 1024 * 1024) return false;
                data = new byte[(int)length];
                int count = 0;
                while (count < data.Length)
                {
                    int n = file.Read(data, count, data.Length - count);
                    if (n <= 0) return false;
                    count += n;
                }
                if (file.ReadByte() != -1) return false;
            }
            string text = new UTF8Encoding(false, true).GetString(data).TrimStart('\ufeff');
            char multi = '\0';
            int nesting = 0;
            bool desktop = false, root = true, seenDesktop = false, seenVisible = false;
            using (var lines = new StringReader(text))
            {
                string raw;
                while ((raw = lines.ReadLine()) != null)
                {
                    bool continuation = multi != '\0' || nesting > 0;
                    char quote = '\0';
                    int stop = raw.Length;
                    for (int i = 0; i < raw.Length; i++)
                    {
                        char c = raw[i];
                        if (multi != '\0')
                        {
                            if (multi == '"' && c == '\\') { i++; continue; }
                            if (c == multi && i + 2 < raw.Length && raw[i+1] == c && raw[i+2] == c)
                            {
                                i += 2;
                                while (i + 1 < raw.Length && raw[i+1] == c) i++;
                                multi = '\0';
                            }
                            continue;
                        }
                        if (quote != '\0')
                        {
                            if (quote == '"' && c == '\\') { i++; continue; }
                            if (quote == c) quote = '\0';
                            continue;
                        }
                        if (c == '#') { stop = i; break; }
                        if (c == '"' || c == '\'')
                        {
                            if (i + 2 < raw.Length && raw[i+1] == c && raw[i+2] == c) { multi = c; i += 2; }
                            else quote = c;
                        }
                        else if (c == '[' || c == '{') nesting++;
                        else if (c == ']' || c == '}') { if (--nesting < 0) return false; }
                    }
                    if (quote != '\0') return false;
                    if (continuation) continue;
                    string line = raw.Substring(0, stop).Trim();
                    if (line.Length == 0) continue;
                    if (line[0] == '[')
                    {
                        if (nesting != 0 || !line.EndsWith("]", StringComparison.Ordinal)) return false;
                        root = false;
                        desktop = SimpleToken(line.Substring(1, line.Length-2)) == "desktop";
                        if (desktop && seenDesktop) return false;
                        seenDesktop |= desktop;
                        continue;
                    }
                    if (!desktop && !root) continue;
                    int equals = line.IndexOf('=');
                    if (equals < 1) return false;
                    string key = line.Substring(0, equals).Trim();
                    if (root)
                    {
                        int dot = key.IndexOf('.');
                        if (dot < 0)
                        {
                            // Inline desktop tables are not written by the supported app.
                            if (SimpleToken(key) == "desktop") return false;
                            continue;
                        }
                        if (SimpleToken(key.Substring(0, dot)) != "desktop") continue;
                        key = key.Substring(dot + 1);
                    }
                    key = SimpleToken(key);
                    string value = line.Substring(equals+1).Trim();
                    if (key == "avatar-overlay-pet-visible")
                    {
                        if (seenVisible || (value != "true" && value != "false")) return false;
                        seenVisible = true;
                        visible = value == "true";
                    }
                    else if (key == "selected-avatar-id")
                    {
                        if (hasId || value.Length < 2 || (value[0] != '"' && value[0] != '\'') ||
                            value[value.Length-1] != value[0]) return false;
                        hasId = true;
                        id = SimpleToken(value);
                    }
                }
            }
            return multi == '\0' && nesting == 0;
        }

        // Windows provides winsqlite3.dll; no NuGet dependency, external process,
        // database copy, or network lookup. Queries retrieve only the two required values.
        private static class Sqlite
        {
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_open_v2(byte[] path, out IntPtr database, int flags, IntPtr vfs);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_close(IntPtr database);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_prepare_v2(IntPtr database, byte[] sql, int length, out IntPtr statement, IntPtr tail);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_bind_text(IntPtr statement, int index, byte[] text, int length, IntPtr destroy);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_step(IntPtr statement);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_column_bytes(IntPtr statement, int index);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_finalize(IntPtr statement);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("winsqlite3.dll", ExactSpelling = true, CallingConvention = CallingConvention.Winapi)]
            internal static extern int sqlite3_busy_timeout(IntPtr database, int milliseconds);
        }

        private static byte[] Utf8Z(string value)
        {
            return Encoding.UTF8.GetBytes(value + "\0");
        }

        private static string ReadSetting(IntPtr database, string scope, string key)
        {
            IntPtr statement = IntPtr.Zero;
            try
            {
                const string sql = "SELECT value FROM settings WHERE scope=?1 AND key=?2 LIMIT 2";
                if (Sqlite.sqlite3_prepare_v2(database, Utf8Z(sql), -1, out statement, IntPtr.Zero) != 0 ||
                    Sqlite.sqlite3_bind_text(statement, 1, Utf8Z(scope), -1, new IntPtr(-1)) != 0 ||
                    Sqlite.sqlite3_bind_text(statement, 2, Utf8Z(key), -1, new IntPtr(-1)) != 0 ||
                    Sqlite.sqlite3_step(statement) != 100) return null;
                IntPtr value = Sqlite.sqlite3_column_text(statement, 0);
                int bytes = Sqlite.sqlite3_column_bytes(statement, 0);
                if (value == IntPtr.Zero || bytes <= 0 || bytes > 256 * 1024) return null;
                var copy = new byte[bytes];
                Marshal.Copy(value, copy, 0, bytes);
                string json = new UTF8Encoding(false, true).GetString(copy);
                // Ambiguous duplicate row or a busy/failed query must not guess.
                return Sqlite.sqlite3_step(statement) == 101 ? json : null;
            }
            finally
            {
                if (statement != IntPtr.Zero) Sqlite.sqlite3_finalize(statement);
            }
        }

        internal static string ReadDatabaseSelection(string path)
        {
            IntPtr database = IntPtr.Zero;
            try
            {
                if (!File.Exists(path) || Sqlite.sqlite3_open_v2(Utf8Z(path), out database, 1, IntPtr.Zero) != 0)
                    return null;
                Sqlite.sqlite3_busy_timeout(database, 200);
                var serializer = new JavaScriptSerializer { MaxJsonLength = 256 * 1024 };
                string raw = ReadSetting(database, "global", "electron-renderer-content-owner");
                if (raw == null) return null;
                string owner = serializer.DeserializeObject(raw) as string;
                // The content owner is the opaque 64-character hash used in the scope name.
                if (owner == null || owner.Length != 64) return null;
                foreach (char ch in owner)
                    if (!Uri.IsHexDigit(ch)) return null;
                string selection = ReadSetting(database, "electron-owner-atoms:" + owner, SelectionKey);
                if (selection == null) return null;
                // A concurrent account switch invalidates the first lookup.
                if (ReadSetting(database, "global", "electron-renderer-content-owner") != raw) return null;
                var map = serializer.DeserializeObject(selection) as Dictionary<string, object>;
                if (map == null || map.Count != 1) return null;
                foreach (object value in map.Values)
                {
                    string id = value as string;
                    return id != null && Names.ContainsKey(id) ? id : null;
                }
            }
            catch { }
            finally
            {
                if (database != IntPtr.Zero) Sqlite.sqlite3_close(database);
            }
            return null;
        }

        internal static string ReadSelection(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length < 2 || info.Length > 16L * 1024 * 1024) return null;
                string json;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                    json = reader.ReadToEnd();
                var serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                var root = serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return null;
                Dictionary<string, object> selections = null;
                // The known selection key is nested in an app state object. Do not retain or
                // expose owner identifiers, auth state, or unrelated values from this file.
                foreach (object value in root.Values)
                {
                    var children = value as Dictionary<string, object>;
                    object raw;
                    if (children == null || !children.TryGetValue(SelectionKey, out raw)) continue;
                    if (selections != null) return null;
                    selections = raw as Dictionary<string, object>;
                    if (selections == null) return null;
                }
                // With more than one owner record, active ownership is ambiguous. Fail closed.
                if (selections == null || selections.Count != 1) return null;
                foreach (object value in selections.Values)
                {
                    string id = value as string;
                    return id != null && Names.ContainsKey(id) ? id : null;
                }
            }
            catch { }
            return null;
        }

        private static Dictionary<string, object> Map(Dictionary<string, object> node, string key)
        {
            object value;
            return node != null && node.TryGetValue(key, out value)
                ? value as Dictionary<string, object> : null;
        }

        internal static ImageSource ReadIcon(string archive, string id)
        {
            if (string.IsNullOrEmpty(archive) || id == null || !Names.ContainsKey(id)) return null;
            try
            {
                using (var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(file))
                {
                    // Electron ASAR header: pickle lengths and JSON tree. Entry offsets are
                    // relative to the data area, NOT the start of the archive.
                    if (reader.ReadUInt32() != 4) return null;
                    uint header = reader.ReadUInt32();
                    uint payload = reader.ReadUInt32();
                    uint jsonLength = reader.ReadUInt32();
                    if (header != payload + 4 || jsonLength > payload || jsonLength > 16 * 1024 * 1024 ||
                        8L + header > file.Length || jsonLength > file.Length - file.Position) return null;
                    var serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    var root = serializer.DeserializeObject(new UTF8Encoding(false, true).GetString(
                        reader.ReadBytes((int)jsonLength))) as Dictionary<string, object>;
                    var assets = Map(Map(Map(Map(Map(root, "files"), "webview"), "files"), "assets"), "files");
                    if (assets == null) return null;
                    BitmapSource match = null;
                    foreach (var pair in assets)
                    {
                        if (!pair.Key.StartsWith(id + "-spritesheet-v", StringComparison.Ordinal) ||
                            !pair.Key.EndsWith(".webp", StringComparison.Ordinal)) continue;
                        var entry = pair.Value as Dictionary<string, object>;
                        object rawSize, rawOffset;
                        long size, offset;
                        if (entry == null || !entry.TryGetValue("size", out rawSize) || !entry.TryGetValue("offset", out rawOffset) ||
                            !long.TryParse(Convert.ToString(rawSize), out size) ||
                            !long.TryParse(Convert.ToString(rawOffset), out offset) || size <= 0 || size > 4L * 1024 * 1024 ||
                            offset < 0 || offset > file.Length - 8L - header ||
                            size > file.Length - 8L - header - offset) continue;
                        file.Position = 8L + header + offset;
                        using (var data = new MemoryStream(reader.ReadBytes((int)size), false))
                        {
                            BitmapFrame frame = BitmapDecoder.Create(data, BitmapCreateOptions.PreservePixelFormat,
                                BitmapCacheOption.OnLoad).Frames[0];
                            // This package's neutral preview consists of 8 frames in one 208px row.
                            // Reject other layouts, even if they look superficially like the same pet.
                            if (frame.PixelWidth != 8 * 192 || frame.PixelHeight != 208) continue;
                            if (match != null) return null;
                            match = new CroppedBitmap(frame, new Int32Rect(0, 0, 192, 208));
                            match.Freeze();
                        }
                    }
                    return match;
                }
            }
            catch { return null; }
        }
    }
}
