using System;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.View.Front
{
    /// <summary>
    /// 플레이어 프로필 (22.10): 몇 판을 시작했고 끝냈는지, 오프닝을 봤는지, 마지막 판 한 줄.
    /// 런 저장(02 2.9)과 따로 persistentDataPath/profile.json에 둔다. View 전용이라 Sim은 모른다(결정론에 영향 없음).
    /// 파일이 없거나 깨졌으면 첫 판으로 본다.
    /// </summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        public bool openingSeen;
        public int runsStarted;
        public int runsFinished;
        public string lastRunSummary;

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "profile.json");

        /// <summary>아직 한 판도 시작하지 않았다: 오프닝 자동, 프롤로그 주민 소개 전체 (22.4, 22.7).</summary>
        public bool IsFirstRun => runsStarted == 0;

        /// <summary>온보딩 기본값: 끝낸 판이 없으면 켬 (07 7.13 "두 번째 런부터 기본으로 꺼진다", 7.14).</summary>
        public bool TutorialByDefault => runsFinished == 0;

        public static PlayerProfile Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return new PlayerProfile();
                var p = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(path));
                if (p == null) return new PlayerProfile();
                p.runsStarted = Math.Max(0, p.runsStarted);
                p.runsFinished = Math.Max(0, Math.Min(p.runsFinished, p.runsStarted));
                return p;
            }
            catch (Exception)
            {
                return new PlayerProfile(); // 깨진 파일은 첫 판으로
            }
        }

        public void Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(this, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Profile] 저장 실패: {e.Message}");
            }
        }

        public void RunStarted() => runsStarted++;

        public void RunFinished(string summary)
        {
            runsFinished++;
            if (runsStarted < runsFinished) runsStarted = runsFinished;
            lastRunSummary = summary;
        }

        /// <summary>끝난 판 한 줄 (22.3 메뉴의 "지난 이야기"): 함락이면 며칠째 무너졌는지, 아니면 며칠을 버텼는지.</summary>
        public static string Summarize(World world, GameData data)
        {
            bool fallen = world.Log.Permanent.Concat(world.Log.Volatile)
                .Any(e => e.Type == LogType.Phase && e.SubType == nameof(Talehold.Sim.Run.RunPhase.Fallen));
            return data.Strings.Get(fallen ? "front.last.fallen" : "front.last.survived", world.Clock.Day.ToString());
        }
    }
}
