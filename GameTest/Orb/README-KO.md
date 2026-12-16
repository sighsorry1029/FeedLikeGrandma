# 길들이기 구슬과 먹이통 월드 검사

FeedLikeGrandma 폴더에서 실행한다. 기본 입력은 `bin\Debug\FeedLikeGrandma.dll`이다. 다른 DLL을 지정할 때는 `-Options @{ Dll = '절대 경로' }`를 쓴다.

```powershell
.\GameTest\Run.ps1 -ListScenarios
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ PrepareOnly = $true }
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Headless = $true }
.\GameTest\Run.ps1 -Scenario OrbWorld
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Effects = $true }
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Barrel = $true }
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Barrel = $true; NpcGoesLiveDll = $npcDll; ItemDataManagerHostDll = $craftyBoxesDll }
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Hammer = $true }
.\GameTest\Run.ps1 -Scenario OrbWorld -Options @{ Hammer = $true; DataForgeDll = '..\dataforge\bin\Release\DataForge.dll' }
```

각 실행은 별도 월드를 만든다. 같은 프로젝트에서 여러 모드를 시험할 때는 한 번에 하나씩 실행한다. 직접 실행하려면 `.\GameTest\Orb\Run.ps1`, `.\GameTest\Orb\Run.ps1 -Headless`, `.\GameTest\Orb\Run.ps1 -Effects`를 사용한다.

먹이통 호환 검사에서는 `$npcDll`과 `$craftyBoxesDll`에 각각 NPCGoesLive와 ItemDataManager를 내장한 모드 DLL의 절대 경로를 지정한다. ItemDataManager를 지정하면 당근 사본으로 `ItemExtensions.Data`를 호출해 첫 조회 때 등록되는 패치도 활성화한다. 지정한 모드의 `AutoStackItems` 패치가 실제로 등록됐는지 확인한 뒤 멧돼지 급식을 검사한다.

`Effects`에서는 구슬 중앙 문구를 실행 중에 끄고 다시 켜서 성공·대기 안내와 실패·복구 안내가 구분되는지도 검사한다.

| 실행 옵션 | 확인하는 내용 |
| --- | --- |
| `PrepareOnly` | 클라이언트 사본, 공용 데이터 연결과 호스트 빌드 준비. 게임을 실행하지 않는다. |
| `Headless` | 그래픽 없는 클라이언트에서 먹이통 충돌체와 표시 생략, 구슬 몸체와 아이콘 등록, 효과 번들 미로딩, 드롭 데이터와 회수 후 식별자 유지 |
| `Barrel` | 기본 설정의 FLG_FeedBarrel 등록, 건축·보호석 설정, 적설, 4×3 먹이 표시, 재질과 용량 변경, 보관함 접근, 멧돼지 자동 급식, 철거 시 재료와 내용물 반환을 확인한다. `barrel-end*.png`에서 두 단면과 일반 목재를 비교한다. |
| `Hammer` | 기본 건축 비용을 확인하고 테스트 캐릭터에게 먹이통을 해금한다. 망치를 장착해 전부 표시와 기타·보관함·음식에서 버튼이 하나씩 보이는지 검사한다. `DataForgeDll`을 지정하면 해당 DLL을 격리된 월드에 함께 로드하고 DataForge 레이아웃이 활성화됐는지도 확인한다. |
| 기본 | 3.45m와 3.55m에서 일반 상호작용 대상과 길들이기·성장·포만·레벨 진행률 및 웅크리기 먹이 아이콘 표시 여부 확인, 5m 밖 포획 거절, 일반 상호작용 범위 밖에서 단축바로 늑대 포획, 방출·회수, 아이콘과 드롭된 구슬·고리·미니어처 표시 |
| `Effects` | 그래픽·오디오 클라이언트에서 즉시 효과, 야생 개체 거절, 첫 요청 지연과 자동 재전송, 처리 중 다른 구슬 사용 차단, 포획·방출 성공 후 1초 공용 대기와 서버 거절 후 짧은 재시도 제한, 관찰자 중복 통지 처리 |
| `Film` | 기본 검사와 함께 구슬의 10초 회전 구간을 초당 30장으로 촬영한다. 시작과 끝을 포함한 JPG 301장을 만든다. |

그래픽 검사와 효과 검사는 오프라인 로컬 월드에서 수행한다. 관찰자 검사는 같은 프로세스에서 다른 요청자의 알림을 모의한다. 복수 클라이언트 접속, 실제 전용 서버, Steam·PlayFab 인증은 별도 검증 대상이다. [Harebound 모듈](../../../CustomCreatures/Creatures/Harebound)의 `HareRig.cs`와 `HareMesh.cs`가 있으면 추가 미니어처 검사를 수행한다. 두 소스 중 하나라도 없으면 해당 사례만 `SKIP`으로 기록한다.

`Barrel`은 생선·고기·당근이 들어 있는 12칸의 ZDO 인벤토리를 `GameTest\captures\<실행 ID>\barrel-items.dat`에 저장한다. 다른 빌드에서 같은 검사에 `PreviousItems`로 이 파일을 지정하면 새 인스턴스의 `Container.Load`로 복원해 슬롯과 수량을 대조한다. 기존 월드 전체를 다시 여는 검사는 별도로 진행한다.

DataForge의 기존 배치를 검사하려면 `LayoutDirectory`에 이전 실행의 `GameTest\logs\<실행 ID>\Client\host\BepInEx\config\DataForge` 경로를 지정한다. 검사에는 `hammerLayout.reference.yml`, `hammerLayout.on.yml`, `hammerLayout.off.yml`의 복사본을 쓴다. 사용자 지정 배치라면 `ExpectedTags = 'storage'`처럼 기대하는 탭을 지정한다. 기본값은 `misc,storage,food`다.

## 파일과 결과

- Valheim Test Manager가 프로젝트의 `GameTest\runtime\Client`를 준비한다. 호스트는 준비된 게임 원본 DLL을 참조하며 세션에만 설치된다. `StreamingAssets`는 매니저의 읽기 전용 공용 캐시를 쓴다.
- 실행 결과는 `GameTest\logs\<실행 ID>\Client`에 남는다. `creature-input.txt`에 모드 및 호스트 DLL 해시를 기록하고, `world.log`에 전용 검사 결과를 기록한다. 해당 모드의 `PASS OrbWorld`와 `COMPLETE world errors=0`, 매니저의 `restore.json` 복구 성공을 확인한다.
- 세이브는 `GameTest\saves\<실행 ID>\Client`, 검증용 PNG와 선택 촬영한 원본은 `GameTest\captures\<실행 ID>`에 보관한다. 일반 검사에서는 연속 JPG를 만들지 않는다.
- 이전 D 드라이브의 임시 실행기와 별도 게임 사본은 사용하지 않는다. 구버전 Chitin 검사에서 쓰던 발톱과 외피 구조는 현재의 Core·InnerRing·OuterRing·Physics 구조에 맞춰 바꿨다.
- 이전 실행의 캡처·세이브·로그는 `GameTest\history\legacy-world`에 보관한다. 효과 검사에는 이전 최종 검사 소스가 남아 있지 않아 기존 실행 기록과 현재 모드의 처리 순서를 바탕으로 재구성한 사례를 사용한다.
