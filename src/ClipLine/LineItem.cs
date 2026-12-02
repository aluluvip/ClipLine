using System;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipLine
{
    public enum ItemKind { Photo, Note, Link }

    /// <summary>One thing hanging on the line.</summary>
    public class LineItem
    {
        public string Id;
        public ItemKind Kind;
        /// <summary>Image file path (photos), or the URL (links).</summary>
        public string Path;
        /// <summary>Note text, or the link's title.</summary>
        public string Text;
        public bool Pinned;
        public DateTime Created;
        /// <summary>True when the file lives in Tendedero's own folder and may be recycled on removal.</summary>
        public bool Owned;
        public string Hash;
        /// <summary>Where the file went when it came off the line, so Undo can fetch it back.</summary>
        public string TrashPath;

        [NonSerialized] BitmapImage thumb;
        [NonSerialized] bool thumbTried;

        public static LineItem NewPhoto(string path, bool owned, string hash)
        {
            return new LineItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = ItemKind.Photo,
                Path = path,
                Owned = owned,
                Hash = hash,
                Created = DateTime.Now,
            };
        }

        public static LineItem NewNote(string text)
        {
            return new LineItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = ItemKind.Note,
                Text = text,
                Created = DateTime.Now,
            };
        }

        public static LineItem NewLink(string url, string title)
        {
            return new LineItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = ItemKind.Link,
                Path = url,
                Text = string.IsNullOrEmpty(title) ? url : title,
                Created = DateTime.Now,
            };
        }

        /// <summary>Puts a recycled picture back where it was and forgets the trash copy.</summary>
        public bool RestoreFile()
        {
            if (Kind != ItemKind.Photo || string.IsNullOrEmpty(TrashPath)) return false;
            try
            {
                if (!File.Exists(TrashPath)) return false;
                var dir = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Move(TrashPath, Path);
                TrashPath = null;
                return true;
            }
            catch { return false; }
        }

        public string FileName
        {
            get
            {
                try { return Kind == ItemKind.Photo ? System.IO.Path.GetFileName(Path) : null; }
                catch { return null; }
            }
        }

        public bool FileMissing
        {
            get { return Kind == ItemKind.Photo && !string.IsNullOrEmpty(Path) && !File.Exists(Path); }
        }

        /// <summary>A stable tilt for the card, so it does not wobble between redraws.</summary>
        public double Tilt
        {
            get
            {
                int sum = 0;
                foreach (char c in (Id ?? "")) sum = (sum * 31 + c) & 0x7fffffff;
                return ((sum % 51) - 25) / 10.0;   // -2.5 .. 2.5 degrees
            }
        }

        /// <summary>Everything a search should be able to match.</summary>
        public string Haystack
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                if (!string.IsNullOrEmpty(Text)) sb.Append(Text).Append(' ');
                if (!string.IsNullOrEmpty(Path))
                {
                    if (Kind == ItemKind.Link) sb.Append(Path).Append(' ');
                    else
                    {
                        try { sb.Append(System.IO.Path.GetFileNameWithoutExtension(Path)).Append(' '); } catch { }
                    }
                }
                sb.Append(Created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public BitmapImage Thumbnail
        {
            get
            {
                if (Kind != ItemKind.Photo) return null;
                if (thumbTried) return thumb;
                thumbTried = true;
                try
                {
                    if (!File.Exists(Path)) return null;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bmp.UriSource = new Uri(Path, UriKind.Absolute);
                    bmp.DecodePixelWidth = 480;
                    bmp.EndInit();
                    bmp.Freeze();
                    thumb = bmp;
                }
                catch { thumb = null; }
                return thumb;
            }
        }

        public void ForgetThumbnail() { thumb = null; thumbTried = false; }

        public string Host
        {
            get
            {
                try
                {
                    var u = new Uri(Path);
                    return u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host.Substring(4) : u.Host;
                }
                catch { return Path; }
            }
        }
    }
}
