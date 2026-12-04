// 빠른 고리 전용 UnityEngine 대역. 테스트가 쓰는 아주 작은 부분만 흉내 낸다.
// 게임 어셈블리(Data·Sim)는 이 대역을 참조하지 않는다. 테스트 어셈블리만 본다.
//
// 규칙
// - 여기 있는 public static 멤버만 "대역 있음"으로 친다. fast.py가 이 파일을 읽어 판정한다.
// - 새 멤버는 테스트가 실제로 쓸 때만 더한다. 동작은 Unity 원본과 같게 쓴다.
using System;
using System.IO;
using System.Reflection;

namespace UnityEngine
{
    /// <summary>경로만 흉내 낸다. 저장소 루트는 TALEHOLD_ROOT 환경 변수, 없으면 빌드 때 새긴 값이다.</summary>
    public static class Application
    {
        static string _root;

        static string Root
        {
            get
            {
                if (_root != null) return _root;
                string env = Environment.GetEnvironmentVariable("TALEHOLD_ROOT");
                if (!string.IsNullOrEmpty(env)) return _root = Path.GetFullPath(env);
                foreach (var a in typeof(Application).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
                    if (a.Key == "TaleholdRoot") return _root = Path.GetFullPath(a.Value);
                throw new InvalidOperationException("저장소 루트를 모른다. TALEHOLD_ROOT를 설정한다");
            }
        }

        /// <summary>Unity와 같이 '/' 구분자, 끝 '/' 없음.</summary>
        public static string dataPath => Path.Combine(Root, "Assets").Replace('\\', '/');

        public static string streamingAssetsPath => dataPath + "/StreamingAssets";
    }

    /// <summary>로그는 표준 출력으로 보낸다(NUnit이 테스트별로 모은다).</summary>
    public static class Debug
    {
        public static void Log(object message) => Console.WriteLine(message);
    }

    /// <summary>UnityEngine.Mathf와 같은 식(Unity CsReference Mathf.cs).</summary>
    public static class Mathf
    {
        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int value) => Math.Abs(value);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static float Exp(float power) => (float)Math.Exp(power);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static int RoundToInt(float f) => (int)Math.Round(f);
    }
}
