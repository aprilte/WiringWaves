using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>図面・カタログの XML 入出力。</summary>
    public static class XmlStore
    {
        public static string ToXml<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                Write(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static T FromXml<T>(string xml)
        {
            using (var reader = new StringReader(xml)) return Read<T>(reader);
        }

        public static T Clone<T>(T value)
        {
            return FromXml<T>(ToXml(value));
        }

        /// <summary>一時ファイルへ書き終えてから置き換える（書き込み途中の異常終了で元ファイルを壊さない）。</summary>
        public static void Save<T>(string path, T value)
        {
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            var temp = full + ".tmp";
            using (var stream = File.Create(temp)) Write(stream, value);
            if (File.Exists(full)) File.Replace(temp, full, full + ".bak");
            else File.Move(temp, full);
        }

        public static T Load<T>(string path)
        {
            using (var reader = new StreamReader(path, Encoding.UTF8)) return Read<T>(reader);
        }

        public static Project LoadProject(string path)
        {
            var project = Load<Project>(path);
            if (Project.CurrentFormatVersion < project.FormatVersion)
                throw new InvalidDataException("新しいバージョンのアプリで保存された図面のため開けません（形式 " + project.FormatVersion + "）。");
            return project;
        }

        private static void Write<T>(Stream stream, T value)
        {
            var settings = new XmlWriterSettings
            {
                Indent = true, Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize,
                CheckCharacters = false
            };
            using (var writer = XmlWriter.Create(stream, settings))
                new XmlSerializer(typeof(T)).Serialize(writer, value);
        }

        private static T Read<T>(TextReader source)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false
            };
            using (var reader = XmlReader.Create(source, settings))
                return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
        }
    }
}
