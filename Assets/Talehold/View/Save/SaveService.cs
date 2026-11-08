using System.IO;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Save
{
    /// <summary>
    /// 저장 파일 하나 (02 2.9, 08 8.8): persistentDataPath/Saves/run.json. 임시 파일에 쓴 뒤 이름을 바꿔,
    /// 쓰다가 꺼져도 이전 저장이 남는다.
    /// </summary>
    public static class SaveService
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
        public static string FilePath => Path.Combine(Folder, "run.json");

        public static bool Exists => File.Exists(FilePath);

        public static void Write(SaveData save)
        {
            Directory.CreateDirectory(Folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, SaveSerializer.ToJson(save));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }

        /// <summary>깨진 파일은 InvalidDataException.</summary>
        public static SaveData Read() => SaveSerializer.FromJson(File.ReadAllText(FilePath));

        public static void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
    }
}
