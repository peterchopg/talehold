using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>
    /// 로드된 정의 전체를 검사해 오류를 모은다: 범위 밖 수치, 없는 ID 참조, 중복 ID 등 (08 8.6).
    /// 정의 종류가 늘면 검사 메서드를 추가하고 Validate에서 부른다.
    /// </summary>
    public static class Validator
    {
        public static void Validate(GameData data, List<DataError> errors)
        {
            if (data.Balance != null) ValidateBalance(data.Balance, errors);
        }

        static void ValidateBalance(BalanceDef balance, List<DataError> errors)
        {
            const string source = "balance.json";

            // 02 2.4: 1게임일은 45~90초 범위에서 조정한다.
            if (balance.SecondsPerGameDay < 45f || balance.SecondsPerGameDay > 90f)
                errors.Add(new DataError(source, $"secondsPerGameDay {balance.SecondsPerGameDay}는 45~90이어야 합니다"));

            var speeds = balance.SpeedMultipliers;
            if (speeds == null || speeds.Length == 0)
            {
                errors.Add(new DataError(source, "speedMultipliers가 비어 있습니다"));
            }
            else
            {
                for (int i = 0; i < speeds.Length; i++)
                {
                    if (speeds[i] <= 0)
                        errors.Add(new DataError(source, $"speedMultipliers[{i}]는 양수여야 합니다"));
                    else if (i > 0 && speeds[i] <= speeds[i - 1])
                        errors.Add(new DataError(source, "speedMultipliers는 오름차순이어야 합니다"));
                }
            }

            if (balance.StartHour < 0 || balance.StartHour > 23)
                errors.Add(new DataError(source, $"startHour {balance.StartHour}는 0~23이어야 합니다"));
        }
    }
}
