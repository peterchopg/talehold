using Talehold.Sim.Characters;
using Talehold.Sim.Core;

namespace Talehold.Sim.Economy
{
    /// <summary>
    /// "성 밖 일에 묶여 있다"의 판정 하나 (24.4 올 수 없는 사람, 단계 1a).
    /// 성 밖 채집(일상·의뢰 포함), 목재·약초 탐색, 지형 작업이 저마다 아는 담당자 기록을 한곳에서 본다.
    /// 지형 작업으로 성을 떠난 사람은 상태가 Away라 상태로도 걸린다.
    /// </summary>
    public static class OutsideWork
    {
        public static bool IsOut(World world, Character c)
        {
            if (c == null) return false;
            if (world.Outdoor?.WorkOf(c.Id) != null) return true;
            if (world.Timber?.Worker == c.Id) return true;
            if (world.TerrainWork?.Worker == c.Id) return true;
            return false;
        }
    }
}
