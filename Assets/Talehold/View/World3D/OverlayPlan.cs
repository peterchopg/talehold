using System.Collections.Generic;
using Talehold.Sim.Characters;

namespace Talehold.View.World3D
{
    /// <summary>머리 위 아이콘 고르기 (09 9.17 3단계). 순수 함수.</summary>
    public static class OverlayPlan
    {
        /// <summary>
        /// 말풍선이 떠 있으면 없음. 감정(상호작용)이 emoteSeconds 안이면 감정 아이콘과 떠오른 정도(0~1),
        /// 아니면 활동 아이콘(대기 등 표에 없는 활동은 없음). 반환: (아이콘 정의 "글자|색|그림ID", 떠오름) 또는 null.
        /// </summary>
        public static (string spec, float rise)? HeadIcon(Activity activity, bool hasBubble, float now,
            float emoteAt, float emoteSeconds, string emoteSpec, IReadOnlyDictionary<string, string> activityIcons)
        {
            if (hasBubble) return null;
            if (!string.IsNullOrEmpty(emoteSpec) && emoteSeconds > 0f && now >= emoteAt && now - emoteAt < emoteSeconds)
                return (emoteSpec, (now - emoteAt) / emoteSeconds);
            return activityIcons != null && activityIcons.TryGetValue(activity.ToString(), out var spec) && !string.IsNullOrEmpty(spec)
                ? (spec, 0f)
                : ((string, float)?)null;
        }
    }
}
