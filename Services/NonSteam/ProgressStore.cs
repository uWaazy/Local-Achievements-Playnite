using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK.Models;
using System;
using System.IO;
using System.Linq;
using System.Text;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal static class ProgressStore
    {
        internal static ulong? Minutes(byte[] data, uint id)
        {
            if (data == null) return null;
            var text = ShortcutFile.Utf8.GetString(data).TrimStart('\ufeff');
            Require(VdfText.ValidDocument(text), "TimeError");
            var app = VdfText.Find(VdfText.Parse(text), "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", ShortcutFile.TimeKey(id));
            if (app == null) return null;
            var value = VdfText.Value(app, "Playtime") as string;
            if (value == null) return null;
            Require(uint.TryParse(value, out uint minutes) && minutes <= int.MaxValue, "TimeError");
            return minutes;
        }

        internal static byte[] Export(byte[] data, uint id, ulong seconds)
        {
            ShortcutFile.GameId(id);
            Require(data != null && seconds / 60 <= int.MaxValue, "TimeError");
            string text = ShortcutFile.Utf8.GetString(data);
            bool bom = text.StartsWith("\ufeff", StringComparison.Ordinal);
            if (bom) text = text.Substring(1);
            Require(VdfText.ValidDocument(text), "TimeError");
            Require(VdfText.SetAppPlaytime(text, ShortcutFile.TimeKey(id), seconds / 60, out string result), "TimeError");
            var output = ShortcutFile.Utf8.GetBytes((bom ? "\ufeff" : "") + result);
            Require(Minutes(output, id) == seconds / 60, "TimeError");
            return output;
        }

        internal static byte[] SetMinutes(byte[] data, uint id, ulong? minutes)
        {
            if (minutes.HasValue) return Export(data, id, checked(minutes.Value * 60));
            var text = ShortcutFile.Utf8.GetString(data);
            bool bom = text.StartsWith("\ufeff", StringComparison.Ordinal);
            Require(VdfText.RemovePlaytime(bom ? text.Substring(1) : text, ShortcutFile.TimeKey(id), out var result), "TimeError");
            var output = ShortcutFile.Utf8.GetBytes((bom ? "\ufeff" : "") + result);
            Require(Minutes(output, id) == null, "TimeError");
            return output;
        }

        internal static JObject ReadAchievements(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                    {
                        var document = JObject.Parse(reader.ReadToEnd());
                        Require(document["Items"] is JArray, "ProgressError");
                        return document;
                    }
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                catch (Exception ex) when (attempt < 2 &&
                    (ex is IOException || ex is JsonReaderException || ex is InvalidOperationException))
                {
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        internal static byte[] Json(object value) => ShortcutFile.Utf8.GetBytes(JsonConvert.SerializeObject(value, Formatting.Indented));

        internal static void StageSnapshot(FileBatch batch, string path, Game game, Link link,
            JObject achievements, ulong? playtime = null, DateTime? lastActivity = null)
        {
            var previous = batch.Read(path);
            if (achievements == null && previous != null)
            {
                var saved = JObject.Parse(ShortcutFile.Utf8.GetString(previous));
                Require(Guid.TryParse((string)saved["Game"], out var gameId) && gameId == link.Game &&
                    saved.Value<uint?>("Id") == link.Id, "Changed");
                achievements = saved["SuccessStory"] as JObject;
            }
            batch.Put(path, Snapshot(game, link, achievements, playtime, lastActivity));
        }

        internal static byte[] Snapshot(Game game, Link link, JObject achievements,
            ulong? playtime = null, DateTime? lastActivity = null)
        {
            return Json(new
            {
                link.Game, link.Id, link.GameId, game.Name, game.Description, game.ReleaseDate,
                Playtime = playtime ?? game.Playtime, LastActivity = lastActivity ?? game.LastActivity,
                Developers = game.Developers?.Select(c => c.Name), Publishers = game.Publishers?.Select(c => c.Name),
                Genres = game.Genres?.Select(c => c.Name), SuccessStory = achievements
            });
        }
    }
}
