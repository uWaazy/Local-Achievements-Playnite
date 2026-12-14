using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LocalAchievements.Services
{
    public class Rage9StatRule
    {
        public string StatKey { get; set; }
        public uint StatHash { get; set; }
        public string Qualifier { get; set; }
        public uint QualifierHash { get; set; }
        public string TargetAchievementName { get; set; }
        public bool IsFloat { get; set; }
        public long ThresholdInt { get; set; }
        public float ThresholdFloat { get; set; }
    }

    public class Rage9StatSample
    {
        public string Name { get; set; }
        public uint Hash { get; set; }
        public string Qualifier { get; set; }
        public uint QualifierHash { get; set; }
        public bool IsFloat { get; set; }
        public long IntValue { get; set; }
        public float FloatValue { get; set; }
        public DateTime? Timestamp { get; set; }
    }

    public class Rage9UnlockProof
    {
        public string Name { get; set; }
        public string ApiName { get; set; }
        public DateTime DateUnlocked { get; set; }
        public string Source { get; set; }
    }

    public class Rage9ProgressInfo
    {
        public string TargetAchievementName { get; set; }
        public string DisplayText { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public double Value { get; set; }
        public double Percent { get; set; }
        public bool IsMet { get; set; }
    }

    public class Rage9EvaluationResult
    {
        public List<Rage9UnlockProof> Proofs { get; set; } = new List<Rage9UnlockProof>();
        public Dictionary<string, Rage9ProgressInfo> ProgressByNormalizedTitle { get; set; } = new Dictionary<string, Rage9ProgressInfo>(StringComparer.OrdinalIgnoreCase);
        public string SourceFileUsed { get; set; }
        public int StatsRead { get; set; }
        public int EventsRead { get; set; }
    }

    public static class Rage9StatsService
    {
        public const string PlatinumAchievementName = "Vice Got a Price!";
        public const int ExpectedTotalAchievements = 55;
        public const int RequiredForPlatinum = 54;

        private static readonly string[] SharedStateFileNames =
        {
            "rage9-achievements-events.json",
            "local-runner-state.json"
        };

        private static readonly List<Rage9StatRule> VerifiedRules = BuildVerifiedRules();

        public static IReadOnlyList<Rage9StatRule> Rules => VerifiedRules;

        private static List<Rage9StatRule> BuildVerifiedRules()
        {
            return new List<Rage9StatRule>
            {
                IntRule("robbedvaultsunique", null, 5, "Maximum Withdrawal"),
                IntRule("lifetimemoneyearned", "soldcash", 250000, "Dime on the Dollar"),
                IntRule("uniquemeditations", null, 15, "Positive Mental Attitude"),
                IntRule("uniqueraceswon", null, 20, "Earn Cash, Not Kudos"),
                IntRule("shootingrangegoldmedals", null, 42, "The Shootist"),
                IntRule("droneracesroutescompleted", null, 42, "Top Fun"),
                IntRule("uniquestuntscompleted", "totalstunts", 250, "Cunning Stunts"),
                IntRule("challengescompleted", null, 50, "One Last Thing"),
                IntRule("studied", "0x2b12592f", 100, "Whip It Good"),
                IntRule("0xa49f352b", null, 1, "Fair Game"),
                IntRule("0x40af8eca", "arcadegameany", 1, "Stick Fiddler"),
                FloatRule("totalprogressmade", null, 99.99f, "A Long Road")
            };
        }

        private static Rage9StatRule IntRule(string statKey, string qualifier, long threshold, string targetName)
        {
            return new Rage9StatRule
            {
                StatKey = statKey,
                StatHash = ResolveHash(statKey),
                Qualifier = qualifier,
                QualifierHash = string.IsNullOrEmpty(qualifier) ? 0u : ResolveHash(qualifier),
                TargetAchievementName = targetName,
                IsFloat = false,
                ThresholdInt = threshold
            };
        }

        private static Rage9StatRule FloatRule(string statKey, string qualifier, float threshold, string targetName)
        {
            return new Rage9StatRule
            {
                StatKey = statKey,
                StatHash = ResolveHash(statKey),
                Qualifier = qualifier,
                QualifierHash = string.IsNullOrEmpty(qualifier) ? 0u : ResolveHash(qualifier),
                TargetAchievementName = targetName,
                IsFloat = true,
                ThresholdFloat = threshold
            };
        }

        public static uint ComputeJoaat32(string input)
        {
            if (string.IsNullOrEmpty(input)) return 0u;

            byte[] bytes = Encoding.UTF8.GetBytes(input.ToLowerInvariant());
            uint hash = 0u;
            for (int i = 0; i < bytes.Length; i++)
            {
                hash += bytes[i];
                hash += (hash << 10);
                hash ^= (hash >> 6);
            }
            hash += (hash << 3);
            hash ^= (hash >> 11);
            hash += (hash << 15);
            return hash;
        }

        public static uint ResolveHash(string keyOrHex)
        {
            if (string.IsNullOrWhiteSpace(keyOrHex)) return 0u;

            string trimmed = keyOrHex.Trim();
            if (TryParseHexUint(trimmed, out uint parsed))
                return parsed;

            return ComputeJoaat32(trimmed);
        }

        public static bool TryParseHexUint(string text, out uint value)
        {
            value = 0u;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string trimmed = text.Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(trimmed.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

            return false;
        }

        public static int DecodeStatInt32(uint rawValue, uint objPlus18Mask)
        {
            return unchecked((int)(rawValue ^ objPlus18Mask));
        }

        public static float DecodeStatFloat(uint rawValue, uint objPlus18Mask)
        {
            uint decoded = rawValue ^ objPlus18Mask;
            return BitConverter.ToSingle(BitConverter.GetBytes(decoded), 0);
        }

        public static Rage9EvaluationResult Evaluate(IEnumerable<string> runnerExePaths, string pluginUserDataPath, string customSavesPath = null)
        {
            var result = new Rage9EvaluationResult();
            var candidateFiles = FindCandidateStateFiles(runnerExePaths, pluginUserDataPath, customSavesPath);

            var allStats = new List<Rage9StatSample>();
            var now = DateTime.Now;

            foreach (string file in candidateFiles)
            {
                try
                {
                    string json;
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs, Encoding.UTF8))
                        json = sr.ReadToEnd();

                    if (string.IsNullOrWhiteSpace(json)) continue;

                    var root = JObject.Parse(json);
                    if (result.SourceFileUsed == null) result.SourceFileUsed = Path.GetFileName(file);

                    DateTime fileFallbackTime = File.GetLastWriteTime(file);
                    ReadRuntimeEvents(root, fileFallbackTime, result);
                    ReadStatSamples(root, fileFallbackTime, allStats);
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log($"[RAGE9] Could not parse state file {Path.GetFileName(file)}: {ex.Message}");
                }
            }

            result.StatsRead = allStats.Count;
            EvaluateStatRules(allStats, now, result);

            return result;
        }

        private static List<string> FindCandidateStateFiles(IEnumerable<string> runnerExePaths, string pluginUserDataPath, string customSavesPath)
        {
            var dirs = new List<string>();
            Action<string> addDir = (d) =>
            {
                if (!string.IsNullOrWhiteSpace(d)
                    && Directory.Exists(d)
                    && !dirs.Any(x => string.Equals(x, d, StringComparison.OrdinalIgnoreCase)))
                {
                    dirs.Add(d);
                }
            };

            if (!string.IsNullOrWhiteSpace(customSavesPath))
                addDir(customSavesPath.Trim());

            if (runnerExePaths != null)
            {
                foreach (string exePath in runnerExePaths)
                {
                    if (string.IsNullOrWhiteSpace(exePath)) continue;
                    try
                    {
                        string dir = File.Exists(exePath) ? Path.GetDirectoryName(exePath) : (Directory.Exists(exePath) ? exePath : Path.GetDirectoryName(exePath));
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                        addDir(dir);
                        addDir(Path.Combine(dir, "saves"));

                        string dataDir = Path.Combine(dir, "data");
                        if (Directory.Exists(dataDir))
                        {
                            foreach (string sub in Directory.GetDirectories(dataDir))
                            {
                                addDir(sub);
                                addDir(Path.Combine(sub, "saves"));
                            }
                        }
                    }
                    catch { }
                }
            }

            addDir(pluginUserDataPath);

            var files = new List<string>();
            foreach (string dir in dirs)
            {
                foreach (string fileName in SharedStateFileNames)
                {
                    string full = Path.Combine(dir, fileName);
                    if (File.Exists(full))
                        files.Add(full);
                }
            }

            return files;
        }

        private static void ReadRuntimeEvents(JObject root, DateTime fallbackTime, Rage9EvaluationResult result)
        {
            var unlockedToken = root["unlocked"] ?? root["events"];
            var unlockedArray = unlockedToken as JArray;
            if (unlockedArray == null) return;

            foreach (var item in unlockedArray)
            {
                if (item.Type == JTokenType.String)
                {
                    string name = item.Value<string>();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        result.Proofs.Add(new Rage9UnlockProof
                        {
                            Name = name.Trim(),
                            DateUnlocked = fallbackTime,
                            Source = "runtime-event"
                        });
                        result.EventsRead++;
                    }
                    continue;
                }

                var obj = item as JObject;
                if (obj == null) continue;

                string achName = (obj.Value<string>("name") ?? obj.Value<string>("title") ?? "").Trim();
                string apiName = (obj.Value<string>("apiName") ?? obj.Value<string>("id") ?? "").Trim();
                if (string.IsNullOrEmpty(achName) && string.IsNullOrEmpty(apiName)) continue;

                DateTime date = ParseDate(obj["dateUnlocked"] ?? obj["timestamp"], fallbackTime);

                result.Proofs.Add(new Rage9UnlockProof
                {
                    Name = achName,
                    ApiName = apiName,
                    DateUnlocked = date,
                    Source = "runtime-event"
                });
                result.EventsRead++;
            }
        }

        private static void ReadStatSamples(JObject root, DateTime fallbackTime, List<Rage9StatSample> samples)
        {
            var statsToken = root["stats"] ?? root["cstats"];
            if (statsToken == null) return;

            if (statsToken is JArray arr)
            {
                foreach (var entry in arr.OfType<JObject>())
                {
                    var sample = ParseStatObject(entry, fallbackTime);
                    if (sample != null) samples.Add(sample);
                }
            }
            else if (statsToken is JObject map)
            {
                foreach (var prop in map.Properties())
                {
                    if (prop.Value is JObject nested)
                    {
                        if (nested["name"] == null && nested["hash"] == null)
                            nested["name"] = prop.Name;
                        var sample = ParseStatObject(nested, fallbackTime);
                        if (sample != null) samples.Add(sample);
                    }
                    else if (prop.Value.Type == JTokenType.Integer || prop.Value.Type == JTokenType.Float)
                    {
                        bool isFloat = prop.Value.Type == JTokenType.Float;
                        samples.Add(new Rage9StatSample
                        {
                            Name = prop.Name,
                            Hash = ResolveHash(prop.Name),
                            IsFloat = isFloat,
                            IntValue = isFloat ? (long)prop.Value.Value<double>() : prop.Value.Value<long>(),
                            FloatValue = prop.Value.Value<float>(),
                            Timestamp = fallbackTime
                        });
                    }
                }
            }
        }

        private static Rage9StatSample ParseStatObject(JObject obj, DateTime fallbackTime)
        {
            string name = (obj.Value<string>("name") ?? obj.Value<string>("key") ?? "").Trim();
            string hashStr = (obj.Value<string>("hash") ?? "").Trim();
            uint hash = !string.IsNullOrEmpty(hashStr) ? ResolveHash(hashStr) : ResolveHash(name);
            if (hash == 0u) return null;

            string qualifier = (obj.Value<string>("qualifier") ?? obj.Value<string>("owner") ?? "").Trim();
            uint qualHash = string.IsNullOrEmpty(qualifier) ? 0u : ResolveHash(qualifier);

            bool isFloat = obj.Value<bool?>("isFloat") ?? false;
            long intVal = 0;
            float floatVal = 0f;

            var rawToken = obj["rawValue"] ?? obj["raw"];
            var maskToken = obj["xorMask"] ?? obj["objPlus18"];
            if (rawToken != null && maskToken != null && TryReadUint(rawToken, out uint raw) && TryReadUint(maskToken, out uint mask))
            {
                if (isFloat)
                {
                    floatVal = DecodeStatFloat(raw, mask);
                    intVal = (long)floatVal;
                }
                else
                {
                    int decoded = DecodeStatInt32(raw, mask);
                    intVal = decoded;
                    floatVal = decoded;
                }
            }
            else if (obj["value"] != null)
            {
                var valTok = obj["value"];
                if (valTok.Type == JTokenType.Float || isFloat)
                {
                    isFloat = true;
                    floatVal = valTok.Value<float>();
                    intVal = (long)floatVal;
                }
                else if (valTok.Type == JTokenType.Integer)
                {
                    intVal = valTok.Value<long>();
                    floatVal = intVal;
                }
                else if (valTok.Type == JTokenType.String)
                {
                    string s = valTok.Value<string>();
                    if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedF))
                    {
                        floatVal = parsedF;
                        intVal = (long)parsedF;
                    }
                }
            }
            else
            {
                return null;
            }

            return new Rage9StatSample
            {
                Name = name,
                Hash = hash,
                Qualifier = qualifier,
                QualifierHash = qualHash,
                IsFloat = isFloat,
                IntValue = intVal,
                FloatValue = floatVal,
                Timestamp = ParseDate(obj["timestamp"], fallbackTime)
            };
        }

        private static void EvaluateStatRules(List<Rage9StatSample> samples, DateTime fallbackTime, Rage9EvaluationResult result)
        {
            foreach (var rule in VerifiedRules)
            {
                var matched = FindMatchingSample(samples, rule);
                if (matched == null) continue;

                bool isMet = rule.IsFloat
                    ? matched.FloatValue >= rule.ThresholdFloat
                    : matched.IntValue >= rule.ThresholdInt;

                double maxVal = rule.IsFloat ? rule.ThresholdFloat : rule.ThresholdInt;
                double curVal = rule.IsFloat ? matched.FloatValue : matched.IntValue;
                if (curVal < 0) curVal = 0;
                double pct = maxVal > 0 ? Math.Min(100.0, (curVal * 100.0) / maxVal) : 0.0;

                string display = rule.IsFloat
                    ? $"{curVal.ToString("0.##", CultureInfo.InvariantCulture)}% / {maxVal.ToString("0.##", CultureInfo.InvariantCulture)}%"
                    : $"{matched.IntValue} / {rule.ThresholdInt} ({pct:0.#}%)";

                string normalized = CustomRunnerSyncService.NormalizeTitle(rule.TargetAchievementName);
                result.ProgressByNormalizedTitle[normalized] = new Rage9ProgressInfo
                {
                    TargetAchievementName = rule.TargetAchievementName,
                    DisplayText = display,
                    Min = 0.0,
                    Max = maxVal,
                    Value = curVal,
                    Percent = pct,
                    IsMet = isMet
                };

                if (isMet)
                {
                    result.Proofs.Add(new Rage9UnlockProof
                    {
                        Name = rule.TargetAchievementName,
                        DateUnlocked = matched.Timestamp ?? fallbackTime,
                        Source = "cstats-threshold"
                    });
                }
            }
        }

        private static Rage9StatSample FindMatchingSample(List<Rage9StatSample> samples, Rage9StatRule rule)
        {
            Rage9StatSample best = null;

            foreach (var s in samples)
            {
                if (s.Hash != rule.StatHash) continue;

                if (rule.QualifierHash != 0u)
                {
                    if (s.QualifierHash != 0u && s.QualifierHash != rule.QualifierHash)
                        continue;
                    if (s.QualifierHash == 0u && samples.Any(x => x.Hash == rule.StatHash && x.QualifierHash == rule.QualifierHash))
                        continue;
                }

                if (best == null)
                {
                    best = s;
                }
                else if (rule.IsFloat ? s.FloatValue > best.FloatValue : s.IntValue > best.IntValue)
                {
                    best = s;
                }
            }

            return best;
        }

        private static bool TryReadUint(JToken token, out uint value)
        {
            value = 0u;
            if (token == null) return false;
            if (token.Type == JTokenType.Integer)
            {
                long v = token.Value<long>();
                value = unchecked((uint)v);
                return true;
            }
            if (token.Type == JTokenType.String)
            {
                string s = token.Value<string>()?.Trim() ?? "";
                if (TryParseHexUint(s, out value)) return true;
                return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            }
            return false;
        }

        private static DateTime ParseDate(JToken token, DateTime fallback)
        {
            if (token == null) return fallback;

            if (token.Type == JTokenType.Date)
            {
                DateTime dt = token.Value<DateTime>();
                if (dt.Year > 2000) return dt.ToLocalTime();
            }
            else if (token.Type == JTokenType.Integer)
            {
                long unix = token.Value<long>();
                if (unix > 946684800)
                    return DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
            }
            else if (token.Type == JTokenType.String)
            {
                if (DateTime.TryParse(token.Value<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime parsed) && parsed.Year > 2000)
                    return parsed;
            }

            return fallback;
        }
    }
}
