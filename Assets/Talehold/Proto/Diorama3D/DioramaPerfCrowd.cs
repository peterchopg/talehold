using UnityEngine;

namespace Talehold.Proto.Diorama
{
    /// <summary>2차 아트 시험 성능 측정용 주민 무리. -dioramaPerf 인자로 실행했을 때만 켠다(평소 화면에는 나오지 않는다).</summary>
    public sealed class DioramaPerfCrowd : MonoBehaviour
    {
        void Awake()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dioramaPerf") < 0) return;
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(true);
        }
    }
}
