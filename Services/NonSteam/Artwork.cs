using Playnite.SDK;
using Playnite.SDK.Models;
using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class Artwork
    {
        internal static readonly string[] Suffixes = { "p", "", "_hero", "_logo", "_icon" };
        internal static readonly string[] Labels = { "Cover", "Wide", "Hero", "Logo", "Icon" };
        internal static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".webp", ".ico" };
        internal string PathName;
        internal string Suffix;
        internal byte[] Bytes;
        internal BitmapSource Preview;
        internal bool Selected;

        internal static string Digest(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(data));
        }

        internal static string Existing(string grid, uint id, string suffix) =>
            Extensions.Select(ext => Path.Combine(grid, id + suffix + ext)).FirstOrDefault(File.Exists);

        internal static string Source(IPlayniteAPI api, Game game, int index)
        {
            string media = new[] { game.CoverImage, null, game.BackgroundImage, null, game.Icon }[index];
            if (index == 1 || index == 3)
            {
                string folder = Path.Combine(api.Paths.ConfigurationPath, "ExtraMetadata", "games", game.Id.ToString());
                foreach (string stem in index == 3 ? new[] { "Logo" } : new[] { "Banner", "Grid", "HorizontalCover" })
                    foreach (string ext in Extensions)
                    {
                        string path = Path.Combine(folder, stem + ext);
                        if (File.Exists(path)) return path;
                    }
                return null;
            }
            if (string.IsNullOrWhiteSpace(media) || media.Contains("://")) return null;
            return Path.IsPathRooted(media) ? media : api.Database.GetFullFilePath(media);
        }

        internal static Artwork Load(string path, string suffix)
        {
            var art = new Artwork { PathName = path, Suffix = suffix };
            if (!File.Exists(path)) return art;
            return LoadBytes(File.ReadAllBytes(path), suffix, path);
        }

        internal static Artwork LoadBytes(byte[] rawBytes, string suffix, string label)
        {
            var art = new Artwork { PathName = label, Suffix = suffix };
            if (rawBytes == null || rawBytes.Length == 0) return art;
            using (var input = new MemoryStream(rawBytes))
            {
                var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
                frame.Freeze();
                art.Preview = frame;
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(frame));
                using (var output = new MemoryStream())
                {
                    png.Save(output);
                    art.Bytes = output.ToArray();
                }
            }
            return art;
        }

        internal void Stage(FileBatch batch, Link link, string grid, ShortcutFile.Node node)
        {
            if (!Selected || Bytes == null) return;
            string stem = Path.Combine(grid, link.Id + Suffix);
            foreach (var ext in Extensions)
                if (ext != ".png") batch.Put(stem + ext, null);
            batch.Put(stem + ".png", Bytes);
            link.ArtHashes[Suffix] = Digest(Bytes);
            if (Suffix == "_icon") node.Set("icon", stem + ".png");
        }
    }
}
