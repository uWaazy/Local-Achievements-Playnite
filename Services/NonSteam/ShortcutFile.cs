using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class ShortcutFile
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        internal readonly List<Node> Entries = new List<Node>();

        internal static uint GenerateId(string exe, string name)
        {
            uint crc = uint.MaxValue;
            foreach (byte b in Utf8.GetBytes("\"" + exe + "\"" + name))
            {
                crc ^= b;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            return ~crc | 0x80000000u;
        }

        internal static ulong GameId(uint id)
        {
            if (id < 0x80000000u) throw new InvalidDataException();
            return ((ulong)id << 32) | 0x02000000UL;
        }

        internal static string Url(uint id) => "steam://rungameid/" + GameId(id);
        internal static string TimeKey(uint id) => unchecked((int)id).ToString(System.Globalization.CultureInfo.InvariantCulture);

        internal sealed class Node
        {
            internal string Key;
            internal byte Type;
            internal byte[] Value;
            internal readonly List<Node> Children = new List<Node>();

            internal Node Field(string name) => Children.SingleOrDefault(n => string.Equals(n.Key, name, StringComparison.OrdinalIgnoreCase));
            internal string Text(string key)
            {
                var field = Field(key);
                if (field == null) return "";
                if (field.Type != 1) throw new InvalidDataException();
                return Utf8.GetString(field.Value, 0, field.Value.Length - 1);
            }

            internal uint Number(string key)
            {
                var field = Field(key);
                if (field == null) return 0;
                if (field.Type != 2) throw new InvalidDataException();
                return BitConverter.ToUInt32(field.Value, 0);
            }

            internal uint Id => Number("appid");

            private void Set(string key, byte type, byte[] data)
            {
                var field = Field(key);
                if (field == null)
                {
                    field = new Node { Key = key, Type = type };
                    Children.Add(field);
                }
                if (field.Type != type) throw new InvalidDataException();
                field.Value = data;
            }

            internal void Set(string key, string value)
            {
                if (value.Contains('\0')) throw new InvalidDataException();
                Set(key, 1, Utf8.GetBytes(value + "\0"));
            }
            internal void Set(string key, uint number) => Set(key, 2, BitConverter.GetBytes(number));

            internal static Node Create(uint id)
            {
                var node = new Node();
                node.Set("appid", id);
                foreach (string key in new[] { "icon", "ShortcutPath", "DevkitGameID", "FlatpakAppID" })
                    node.Set(key, "");
                foreach (string key in new[] { "IsHidden", "OpenVR", "Devkit", "DevkitOverrideAppID", "LastPlayTime" })
                    node.Set(key, 0u);
                node.Set("AllowDesktopConfig", 1u);
                node.Set("AllowOverlay", 1u);
                node.Children.Add(new Node { Key = "tags" });
                return node;
            }

            internal void Write(BinaryWriter writer)
            {
                writer.Write(Type);
                writer.Write(Utf8.GetBytes(Key + "\0"));
                if (Type != 0) writer.Write(Value);
                else
                {
                    foreach (var child in Children) child.Write(writer);
                    writer.Write((byte)8);
                }
            }
        }

        private static string CString(BinaryReader reader)
        {
            var bytes = new List<byte>();
            byte next;
            while ((next = reader.ReadByte()) != 0) bytes.Add(next);
            return Utf8.GetString(bytes.ToArray());
        }

        private static List<Node> ReadBlock(BinaryReader reader, int depth)
        {
            if (depth > 32) throw new InvalidDataException();
            var nodes = new List<Node>();
            byte type;
            while ((type = reader.ReadByte()) != 8)
            {
                var node = new Node { Key = CString(reader), Type = type };
                nodes.Add(node);
                switch (type)
                {
                    case 0: node.Children.AddRange(ReadBlock(reader, depth + 1)); break;
                    case 1: node.Value = Utf8.GetBytes(CString(reader) + "\0"); break;
                    case 2: case 3: case 4: case 6: node.Value = reader.ReadBytes(4); break;
                    case 7: case 10: node.Value = reader.ReadBytes(8); break;
                    default: throw new InvalidDataException();
                }
            }
            return nodes;
        }

        internal static ShortcutFile Parse(byte[] data)
        {
            var file = new ShortcutFile();
            if (data == null) return file;
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                var root = ReadBlock(reader, 0);
                if (root.Count != 1 || root[0].Type != 0 || root[0].Key != "shortcuts" ||
                    reader.BaseStream.Position != data.Length) throw new InvalidDataException();
                var ids = new HashSet<uint>();
                foreach (var entry in root[0].Children)
                {
                    if (entry.Type != 0 || entry.Key != file.Entries.Count.ToString() ||
                        entry.Id == 0 || !ids.Add(entry.Id) || entry.Text("AppName").Length == 0 ||
                        entry.Text("Exe").Length == 0) throw new InvalidDataException();
                    file.Entries.Add(entry);
                }
            }
            return file;
        }

        internal static byte[] EncodeEntry(Node entry)
        {
            var file = new ShortcutFile();
            file.Entries.Add(entry);
            string key = entry.Key;
            try { return file.Encode(); }
            finally { entry.Key = key; }
        }

        internal byte[] Encode()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                var root = new Node { Key = "shortcuts" };
                for (int index = 0; index < Entries.Count; index++)
                {
                    Entries[index].Key = index.ToString();
                    root.Children.Add(Entries[index]);
                }
                root.Write(writer);
                writer.Write((byte)8);
                return stream.ToArray();
            }
        }
    }
}
