// 빠른 고리에서만 쓰는 어셈블리 설정. 게임 코드가 아니다.
// 테스트 클래스(fixture) 단위로 나란히 돌린다. 한 클래스 안의 테스트는 차례로 돈다.
// 근거: Sim에는 정적 가변 상태가 없고(CLAUDE.md 불변 규칙 3), 테스트의 정적 필드는 클래스마다 따로다.
// Unity EditMode는 차례로 돌린다. 나란히 돌려서만 깨지는 테스트가 보이면 FASTLOOP_SERIAL=1로 다시 돌려 가린다.
#if !FASTLOOP_SERIAL
[assembly: NUnit.Framework.Parallelizable(NUnit.Framework.ParallelScope.Fixtures)]
#endif
