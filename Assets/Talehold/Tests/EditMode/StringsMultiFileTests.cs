using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>문자열을 여러 파일로 나눠 둘 수 있다: strings/&lt;언어&gt;.json과 strings/&lt;언어&gt;/*.json (07 7.12, 08 8.6).</summary>
    public class StringsMultiFileTests
    {
        static string RealDataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "talehold-strings-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "strings"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        void Write(string relative, string json)
        {
            var path = Path.Combine(_dir, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
        }

        /// <summary>strings 항목의 오류만 본다. 작은 시험 데이터에는 꼭 있어야 하는 키가 없으므로 그 오류는 거른다(그것은 따로 시험한다).</summary>
        static List<DataError> StringErrors(DataLoadResult result) =>
            result.Errors.Where(e => e.Source.StartsWith("strings") && !IsMissingRequiredKey(e)).ToList();

        static bool IsMissingRequiredKey(DataError e) => e.Source == "strings/ko" && e.Message.StartsWith("키 \u0027");

        static string ToJson(Dictionary<string, string> table) =>
            "{" + string.Join(",", table.Select(p => "\"" + Esc(p.Key) + "\":\"" + Esc(p.Value) + "\"")) + "}";

        static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        static string Join(IEnumerable<DataError> errors) => string.Join("\n", errors.Select(e => e.ToString()));

        [Test]
        public void Strings_OneFile_ReadsItsKeys()
        {
            Write("strings/ko.json", "{ \"a.one\": \"하나\", \"a.two\": \"둘\" }");
            var data = DataLoader.LoadAll(_dir).Data;
            Assert.AreEqual("하나", data.Strings.Get("a.one"));
            Assert.AreEqual("둘", data.Strings.Get("a.two"));
        }

        [Test]
        public void Strings_FolderOnly_ReadsAllFiles()
        {
            Write("strings/ko/a.json", "{ \"a.one\": \"하나\" }");
            Write("strings/ko/b.json", "{ \"b.one\": \"셋\" }");
            var data = DataLoader.LoadAll(_dir).Data;
            Assert.AreEqual("하나", data.Strings.Get("a.one"));
            Assert.AreEqual("셋", data.Strings.Get("b.one"));
        }

        [Test]
        public void Strings_FileAndFolder_AreMerged()
        {
            Write("strings/ko.json", "{ \"a.one\": \"하나\" }");
            Write("strings/ko/more.json", "{ \"b.one\": \"셋\" }");
            Write("strings/en/more.json", "{ \"a.one\": \"one\" }");
            var data = DataLoader.LoadAll(_dir).Data;
            Assert.AreEqual("하나", data.Languages["ko"].Get("a.one"));
            Assert.AreEqual("셋", data.Languages["ko"].Get("b.one"));
            Assert.AreEqual("one", data.Languages["en"].Get("a.one"), "다른 언어의 같은 키는 겹침이 아니다");
            Assert.IsFalse(data.Languages["ko"].Has("c.none"));
        }

        [Test]
        public void Strings_DuplicateKeyInSameFolder_IsErrorNamingKeyAndBothFiles()
        {
            Write("strings/ko/a.json", "{ \"dup.key\": \"가\" }");
            Write("strings/ko/b.json", "{ \"dup.key\": \"나\" }");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.AreEqual(1, errors.Count, Join(errors));
            StringAssert.Contains("dup.key", errors[0].Message);
            StringAssert.Contains("strings/ko/a.json", errors[0].Message);
            StringAssert.Contains("strings/ko/b.json", errors[0].Message);
            Assert.AreEqual("strings/ko/b.json", errors[0].Source, "겹침을 알아챈 파일이 출처다");
        }

        [Test]
        public void Strings_DuplicateKeyBetweenKoJsonAndFolder_IsErrorAndLaterDoesNotWin()
        {
            Write("strings/ko.json", "{ \"dup.key\": \"가\" }");
            Write("strings/ko/a.json", "{ \"dup.key\": \"나\", \"other\": \"다\" }");
            var result = DataLoader.LoadAll(_dir);
            var errors = StringErrors(result);
            Assert.AreEqual(1, errors.Count, Join(errors));
            StringAssert.Contains("dup.key", errors[0].Message);
            StringAssert.Contains("strings/ko.json", errors[0].Message);
            StringAssert.Contains("strings/ko/a.json", errors[0].Message);
            Assert.AreEqual("가", result.Data.Strings.Get("dup.key"), "뒤의 것이 이기지 않는다");
        }

        [Test]
        public void Strings_DuplicateKeyInsideOneFile_IsErrorNamingKeyAndFile()
        {
            Write("strings/ko.json", "{ \"dup.key\": \"앞\", \"ok.key\": \"좋다\", \"dup.key\": \"뒤\" }");
            var result = DataLoader.LoadAll(_dir);
            var errors = StringErrors(result);
            Assert.AreEqual(1, errors.Count, Join(errors));
            StringAssert.Contains("겹", errors[0].Message);
            StringAssert.Contains("dup.key", errors[0].Message);
            StringAssert.Contains("strings/ko.json", errors[0].Message);
            Assert.AreEqual("strings/ko.json", errors[0].Source);
            Assert.IsFalse(result.Data.Strings.Has("dup.key"), "오류가 난 파일의 키는 하나도 합치지 않는다");
            Assert.IsFalse(result.Data.Strings.Has("ok.key"), "오류가 난 파일의 키는 하나도 합치지 않는다");
        }

        [Test]
        public void Strings_DuplicateKeysInsideOneFile_AreCollectedInOneError()
        {
            Write("strings/ko/a.json", "{ \"x.one\": \"1\", \"y.two\": \"2\", \"x.one\": \"3\", \"y.two\": \"4\", \"z.ok\": \"5\" }");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.AreEqual(1, errors.Count, Join(errors));
            StringAssert.Contains("x.one", errors[0].Message);
            StringAssert.Contains("y.two", errors[0].Message);
            StringAssert.DoesNotContain("z.ok", errors[0].Message);
            StringAssert.Contains("strings/ko/a.json", errors[0].Message);
        }

        [Test]
        public void Strings_SameNameAtNestedDepth_IsNotADuplicateKeyError()
        {
            // 문자열 파일은 평평한 객체다. 값이 객체면 겹침이 아니라 지금까지의 읽기 오류다.
            Write("strings/ko.json", "{ \"a.one\": \"x\", \"n\": { \"a.one\": \"y\", \"a.one\": \"z\" } }");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.IsNotEmpty(errors, "값이 문자열이 아니면 지금처럼 오류다");
            Assert.IsFalse(errors.Any(e => e.Message.Contains("겹")), Join(errors));
        }

        [Test]
        public void Strings_EmptyObjectEmptyFileAndBrokenJson_KeepErrorPointingAtTheFile()
        {
            Write("strings/ko/a.json", "{}");
            Assert.AreEqual(0, StringErrors(DataLoader.LoadAll(_dir)).Count);
            Write("strings/ko/b.json", "");
            Write("strings/ko/c.json", "{ \"k\": \"v\", \"k\": ");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.IsTrue(errors.Any(e => e.Source == "strings/ko/b.json"), Join(errors));
            Assert.IsTrue(errors.Any(e => e.Source == "strings/ko/c.json"), Join(errors));
        }

        [Test]
        public void Strings_EmptyFolder_IsFine()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "strings", "ko"));
            Write("strings/ko.json", "{ \"a.one\": \"하나\" }");
            var result = DataLoader.LoadAll(_dir);
            Assert.AreEqual("하나", result.Data.Strings.Get("a.one"));
            Assert.IsFalse(StringErrors(result).Any(e => e.Message.Contains("겹")), Join(StringErrors(result)));
            Directory.CreateDirectory(Path.Combine(_dir, "strings", "en"));
            Assert.IsFalse(DataLoader.LoadAll(_dir).Data.Languages.ContainsKey("en"), "파일이 없으면 언어도 없다");
        }

        [Test]
        public void Strings_NonJsonFiles_AreSkipped()
        {
            Write("strings/ko/a.json", "{ \"a.one\": \"하나\" }");
            Write("strings/ko/notes.txt", "이건 JSON이 아니다 {");
            Write("strings/ko/b.json.bak", "{ \"a.one\": \"겹침\" }");
            Write("strings/readme.md", "# 설명");
            var result = DataLoader.LoadAll(_dir);
            Assert.AreEqual(0, StringErrors(result).Count, Join(StringErrors(result)));
            Assert.AreEqual("하나", result.Data.Strings.Get("a.one"));
            Assert.IsFalse(result.Data.Languages.ContainsKey("readme"));
        }

        [Test]
        public void Strings_SubfolderInsideLanguageFolder_IsNotRead()
        {
            Write("strings/ko/a.json", "{ \"a.one\": \"하나\" }");
            Write("strings/ko/old/a.json", "{ \"a.one\": \"겹침\", \"hidden.key\": \"숨김\" }");
            var result = DataLoader.LoadAll(_dir);
            Assert.AreEqual(0, StringErrors(result).Count, Join(StringErrors(result)));
            Assert.IsFalse(result.Data.Strings.Has("hidden.key"));
        }

        [Test]
        public void Strings_ReadOrder_IsOrdinalByFileName()
        {
            // 서수 순서에서 'B.json'(대문자)이 'a.json'(소문자)보다 앞이다. 겹침 오류가 먼저 읽은 파일을 알려 준다.
            Write("strings/ko/a.json", "{ \"dup.key\": \"가\" }");
            Write("strings/ko/B.json", "{ \"dup.key\": \"나\" }");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.AreEqual(1, errors.Count, Join(errors));
            Assert.AreEqual("strings/ko/a.json", errors[0].Source);
            StringAssert.Contains("strings/ko/B.json와 strings/ko/a.json", errors[0].Message);
        }

        [Test]
        public void Validator_ProblemKey_SourceIsTheFileHoldingIt()
        {
            Write("strings/ko.json", "{ \"ok.key\": \"문제 없음\", \"bad.top\": \"열린 {0\" }");
            Write("strings/ko/x.json", "{ \"bad.folder\": \"{0:은/가}\" }");
            var errors = StringErrors(DataLoader.LoadAll(_dir));
            Assert.IsTrue(errors.Any(e => e.Source == "strings/ko.json" && e.Message.StartsWith("bad.top")), Join(errors));
            Assert.IsTrue(errors.Any(e => e.Source == "strings/ko/x.json" && e.Message.StartsWith("bad.folder")), Join(errors));
            Assert.IsFalse(errors.Any(e => e.Message.StartsWith("ok.key")), Join(errors));
        }

        [Test]
        public void Validator_MissingRequiredKey_SourceIsStringsKo()
        {
            Write("strings/ko/a.json", "{ \"a.one\": \"하나\" }");
            var errors = DataLoader.LoadAll(_dir).Errors.Where(e => e.Source.StartsWith("strings")).ToList();
            var missing = errors.Where(IsMissingRequiredKey).ToList();
            Assert.IsNotEmpty(missing, "감정 키(emotion.*)는 데이터와 상관없이 꼭 있어야 한다");
            Assert.IsTrue(errors.Where(e => e.Message.StartsWith("키 \u0027")).All(e => e.Source == "strings/ko"), Join(errors));
        }
        [Test]
        public void MergeTerrainStrings_SplitKoJson_StillMergesTerrainKeysInSameOrder()
        {
            // 실제 데이터의 ko.json을 폴더의 두 파일로 쪼개도 지형 문자열이 같은 표로 합쳐진다.
            foreach (var file in Directory.GetFiles(RealDataDir, "*.json", SearchOption.AllDirectories))
            {
                string relative = file.Substring(RealDataDir.Length + 1).Replace('\\', '/');
                if (relative == "strings/ko.json") continue;
                var target = Path.Combine(_dir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
            var whole = DataLoader.LoadAll(RealDataDir);
            var all = JsonData.Parse<Dictionary<string, string>>(
                File.ReadAllText(Path.Combine(RealDataDir, "strings", "ko.json")));
            var keys = all.Keys.OrderBy(k => k, System.StringComparer.Ordinal).ToList();
            var first = keys.Take(keys.Count / 2).ToDictionary(k => k, k => all[k]);
            var second = keys.Skip(keys.Count / 2).ToDictionary(k => k, k => all[k]);
            Write("strings/ko/a.json", ToJson(first));
            Write("strings/ko/b.json", ToJson(second));

            var split = DataLoader.LoadAll(_dir);
            Assert.IsTrue(split.IsValid, string.Join("\n", split.Errors.Select(e => e.ToString())));
            var a = whole.Data.Languages["ko"];
            var b = split.Data.Languages["ko"];
            CollectionAssert.AreEquivalent(a.Keys.ToList(), b.Keys.ToList());
            foreach (var key in a.Keys) Assert.AreEqual(a.Raw(key), b.Raw(key), key);
            Assert.IsNotNull(split.Data.Terrains, "지형 문자열은 strings 다음에 합쳐진다");
            foreach (var table in split.Data.Terrains.Strings)
                foreach (var pair in table.Value)
                    Assert.AreEqual(pair.Value, split.Data.Languages[table.Key].Raw(pair.Key), pair.Key);
        }

        [Test]
        public void MergeTerrainStrings_KeyAlreadyInFolderFile_IsStillAnError()
        {
            foreach (var file in Directory.GetFiles(RealDataDir, "*.json", SearchOption.AllDirectories))
            {
                string relative = file.Substring(RealDataDir.Length + 1).Replace('\\', '/');
                if (relative == "strings/ko.json") continue;
                var target = Path.Combine(_dir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
            var real = DataLoader.LoadAll(RealDataDir).Data;
            var terrainKey = real.Terrains.Strings["ko"].Keys.OrderBy(k => k, System.StringComparer.Ordinal).First();
            var all = JsonData.Parse<Dictionary<string, string>>(
                File.ReadAllText(Path.Combine(RealDataDir, "strings", "ko.json")));
            all[terrainKey] = "겹침";
            Write("strings/ko/all.json", ToJson(all));
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Message.Contains("지형의 문자열") && e.Message.Contains(terrainKey)),
                string.Join("\n", result.Errors.Select(e => e.ToString())));
        }

        [Test]
        public void RealData_LoadsUnchanged_NoErrorsAndEveryKeyComesFromKoJsonOrTerrainFiles()
        {
            var result = DataLoader.LoadAll(RealDataDir);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            Assert.AreNotEqual(GameData.FnvOffset, result.Data.ContentHash);
            var sources = result.Data.StringSources["ko"];
            Assert.AreEqual(result.Data.Languages["ko"].Keys.Count(), sources.Count);
            // 기능별 문자열 파일 strings/ko/*.json도 출처가 될 수 있다 (24장 단계 1a의 strings/ko/lord.json부터).
            var allowed = new[] { "strings/ko.json", OldGrowthDef.FileName, RegionalTerrainsDef.FileName };
            Assert.IsTrue(sources.Values.All(s => allowed.Contains(s) || (s.StartsWith("strings/ko/") && s.EndsWith(".json"))),
                string.Join(", ", sources.Values.Distinct()));
            Assert.AreEqual("strings/ko/lord.json", sources["occasion.dinner"], "lord.json의 키가 실제로 읽혔다");
        }
    }
}