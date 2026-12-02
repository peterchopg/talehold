using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.View.Front
{
    /// <summary>
    /// 이야기 보관소 (07 7.10 구현 규칙). 끝난 판의 책을 세계 없이 다시 펼칠 수 있게 남긴다.
    /// 초상화는 원형·종족·직무로 저장한다. View 전용, JsonUtility.
    /// </summary>
    public static class ChronicleArchive
    {
        [Serializable] public sealed class FaceRef { public string archetype, race, job; }
        [Serializable] public sealed class Line { public string text; public bool hasFace; public FaceRef face; }
        [Serializable] public sealed class Page { public string title; public List<FaceRef> cast = new List<FaceRef>(); public List<Line> lines = new List<Line>(); }

        [Serializable]
        public sealed class Book
        {
            public string id, fortress, result, savedUtc;
            public int days;
            public List<Page> pages = new List<Page>();
        }

        public static string DefaultDir => Path.Combine(Application.persistentDataPath, "chronicles");

        static FaceRef Face(World world, CharacterId id)
        {
            var c = world.Characters.Get(id);
            return c == null ? null : new FaceRef { archetype = c.ArchetypeId, race = c.RaceId, job = c.JobId };
        }

        /// <summary>세계의 책을 보관 형식으로. savedUtc는 View가 정한 보관 시각 문자열(현지 시각, 보관 ID와 책등 날짜에 쓴다. 이름은 이전 형식 호환).</summary>
        public static Book From(World world, GameData data, string savedUtc)
        {
            string fortress = ChronicleBook.Fortress(world, data);
            var book = new Book
            {
                fortress = fortress, result = ChronicleBook.Result(world, data), savedUtc = savedUtc,
                days = ChronicleBook.ResultDays(world, ChronicleBook.Fallen(world)),
                id = savedUtc + "-" + new string(fortress.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch) && !char.IsWhiteSpace(ch)).ToArray()),
            };
            foreach (var p in ChronicleBook.Build(world, data))
            {
                var page = new Page { title = p.Title };
                foreach (var id in p.Cast) { var f = Face(world, id); if (f != null) page.cast.Add(f); }
                foreach (var (text, face) in p.Lines)
                {
                    var f = face.HasValue ? Face(world, face.Value) : null;
                    page.lines.Add(new Line { text = text, hasFace = f != null, face = f });
                }
                book.pages.Add(page);
            }
            return book;
        }

        public static string Save(Book book, string dir)
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, book.id + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(book, true), Encoding.UTF8);
            return path;
        }

        /// <summary>보관소의 책들, 새 것부터. 깨진 파일은 건너뛴다.</summary>
        public static List<Book> LoadAll(string dir)
        {
            var books = new List<Book>();
            if (!Directory.Exists(dir)) return books;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    var b = JsonUtility.FromJson<Book>(File.ReadAllText(file, Encoding.UTF8));
                    if (b != null && b.pages != null && b.pages.Count > 0) books.Add(b);
                }
                catch (Exception) { /* 깨진 책은 보관소에 보이지 않는다 */ }
            }
            return books.OrderByDescending(b => b.savedUtc, StringComparer.Ordinal).ToList();
        }

        /// <summary>책 전체를 글로 (책 내보내기).</summary>
        public static string Text(Book book)
        {
            var sb = new StringBuilder();
            foreach (var p in book.pages)
            {
                sb.Append("# ").Append(p.title).Append('\n');
                foreach (var l in p.lines) sb.Append(l.text).Append('\n');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static string ExportText(Book book, string dir)
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, book.id + ".txt");
            File.WriteAllText(path, Text(book), Encoding.UTF8);
            return path;
        }
    }
}
