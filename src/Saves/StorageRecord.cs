using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DuskersAPI
{
    internal sealed class StorageRecord
    {
        private const int Limit = 4 * 1024 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        internal readonly int Schema;
        internal readonly string Value;

        internal StorageRecord(int schema, string value)
        {
            Schema = schema;
            Value = value;
            if (value != null && Utf8.GetByteCount(value) > Limit)
                throw new ArgumentException("A mod record cannot exceed 4 MiB.", nameof(value));
        }

        internal static string Address(string owner, SaveScope scope, string id, string key)
        {
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer, Utf8))
            using (var hash = SHA256.Create())
            {
                writer.Write(owner);
                writer.Write((int)scope);
                writer.Write(id);
                writer.Write(key);
                return BitConverter.ToString(hash.ComputeHash(buffer.ToArray())).Replace("-", "");
            }
        }

        private static string FilePath(string root, string address)
        {
            ProfileMods.RejectLink(root);
            string folder = ProfileMods.FileSystemPath(Path.Combine(root, "ModData"));
            Directory.CreateDirectory(folder);
            ProfileMods.RejectLink(folder);
            string path = ProfileMods.FileSystemPath(Path.Combine(folder, address + ".dat"));
            foreach (string file in new[] { path, path + ".prev", path + ".pending" })
                if (File.Exists(file) || Directory.Exists(file)) ProfileMods.RejectLink(file);
            return path;
        }

        // The last committed file wins. On interruption prefer a valid old
        // generation over a pending write which might never have committed.
        internal static StorageRecord Load(string root, string address)
        {
            string path = FilePath(root, address);
            var record = ReadFile(path);
            if (record != null) return record;
            foreach (string backup in new[] { path + ".prev", path + ".pending" })
            {
                record = ReadFile(backup);
                if (record == null) continue;
                Commit(backup, path, null);
                return record;
            }
            if (File.Exists(path) || File.Exists(path + ".prev"))
                throw new InvalidDataException("No valid generation of " + path + ".");
            return null;
        }

        private static StorageRecord ReadFile(string file)
        {
            if (!File.Exists(file)) return null;
            long length = new FileInfo(file).Length;
            // Header 'D', 'A', format version, schema (Int32), payload and SHA-256.
            if (length < 39 || length > Limit + 39) return null;
            var data = File.ReadAllBytes(file);
            int end = data.Length - 32;
            if (end < 7 || data[0] != 'D' || data[1] != 'A') return null;
            using (var hash = SHA256.Create())
            {
                byte[] digest = hash.ComputeHash(data, 0, end);
                for (int i = 0; i < digest.Length; i++)
                    if (digest[i] != data[end + i]) return null;
            }
            if (data[2] != 1) throw new InvalidDataException("Unsupported mod data format.");
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                reader.ReadBytes(3);
                int schema = reader.ReadInt32();
                if (schema < 0 || (schema == 0 && end != 7)) return null;
                return new StorageRecord(schema, schema == 0 ? null : Utf8.GetString(data, 7, end - 7));
            }
        }

        internal void Save(string root, string address)
        {
            string path = FilePath(root, address);
            string temp = path + ".pending";
            if (File.Exists(temp)) File.Delete(temp);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer, Utf8))
            using (var hash = SHA256.Create())
            {
                writer.Write(new byte[] { (byte)'D', (byte)'A', 1 });
                writer.Write(Schema);
                if (Value != null) writer.Write(Utf8.GetBytes(Value));
                writer.Write(hash.ComputeHash(buffer.GetBuffer(), 0, (int)buffer.Length));
                buffer.WriteTo(output);
            }
            Commit(temp, path, path + ".prev");
        }

        private static void Commit(string temp, string path, string previous)
        {
            if (File.Exists(path)) ProfileFiles.Replace(temp, path, previous);
            else File.Move(temp, path);
        }
    }
}
