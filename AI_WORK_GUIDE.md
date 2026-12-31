# AI 작업 안내서 — Lilly Mod Manager

이 문서는 새 ChatGPT 대화나 다른 AI 세션에서 저장소 작업을 이어가기 위한 프로젝트 전용 안내서다. 이 문서는 작업 방향과 이미 합의된 규칙을 알려주는 보조 자료이며, **실제 최신 소스 코드와 사용자의 최신 요청이 항상 우선**한다.

작업을 시작할 때 이 문서와 `README.md`, `CHANGELOG.txt`, 요청과 직접 관련된 소스 파일을 먼저 읽는다. 저장소에 없는 파일이나 과거 대화의 추정 내용을 존재한다고 가정하지 않는다.

## 1. 저장소와 프로젝트 개요

- 저장소: https://github.com/RimWorldLilly/Lilly-Mod-Manager
- 기본 브랜치: `main`
- 프로젝트: **Lilly - Mod Manager** (`Lilly.ModManager`)
- 대상 게임: RimWorld 1.7
- 게임 모드 언어: C#
- 저장소에는 서로 별도로 빌드되는 두 프로그램이 있다.
  1. RimWorld 게임 안에서 Lilly Framework의 MainMenuButtonRegistry를 이용해 타이틀 기본 버튼 목록에 Mod Manager를 등록하고, 게임 중에는 오른쪽 링크 열 아래에도 버튼을 표시하는 모드
  2. 독립 실행형 Windows 데스크톱 앱(EXE)
- 사용자는 한국어로 요구사항을 전달한다. 작업 설명, 변경 기록, 테스트 결과도 한국어로 보고한다.

**중요:** 게임 내 모드 UI와 Desktop EXE는 같은 프로그램이 아니다. 사용자가 어느 쪽을 요청했는지 먼저 확인하고, 요청하지 않은 쪽은 임의로 수정하지 않는다. 공용 설정/프리셋 데이터의 호환성에 영향을 주는 작업만 양쪽 코드를 함께 검토한다.

## 2. 저장소 구성과 빌드 대상

### 2.1 RimWorld 게임 내 모드

- `Source/`: 게임 내 모드의 C# 소스 코드. 소스 폴더 이름은 `Source`이며 `Mod` 등으로 임의 변경하지 않는다.
- `Assemblies/Lilly.IntegratedModManager.dll`: 게임에서 로드하는 빌드 산출물.
- `About/`, `Languages/`, `LoadFolders.xml`: RimWorld 모드 메타데이터와 리소스.
- 진입점 및 ModSettings 초기화: `Source/IntegratedModManagerMod.cs`
- 메인 관리자 화면: `Source/IntegratedModManagerPage*.cs`
- 적용 전후 비교창: `Source/ManagerApplyChangesDialog.cs`
- 프리셋 불러오기 비교 흐름: `Source/ManagerPresetLoadDialog.cs`

모드 목록 전체 갱신은 `WorkshopItems.RebuildItemsList()`와 `ModLister.RebuildModList()`를 호출하며 설치 모드 전체의 About.xml을 다시 읽는다. 최초 관리자 진입 시 세션당 한 번 갱신하고, 모드 옵션의 `AutoRefreshMods`가 켜져 있으면 관리자 창이 열린 동안 10초 간격으로 전체 갱신한다(기본값 켬). 자동 갱신을 끄면 주기 갱신만 중지되며, 하단 새로고침 버튼은 설정과 무관하게 언제든 전체 갱신을 실행한다. 모드 수가 많은 환경에서는 전체 About.xml 재파싱이 지연을 일으킬 수 있으므로 자동 갱신을 끌 수 있어야 한다. 갱신 후에는 `ModLister.AllInstalledMods`, 신규/버전 변경 태그, Workshop 업로드 상태와 화면 목록을 함께 다시 계산한다. XML 역직렬화 오류를 진단할 때는 같은 모드와 XML 노드에 대한 반복 로그를 세션 단위로 중복 제거하되, 최초 진단에는 모드 경로·PackageId·XML 경로와 원본 예외를 남긴다.

타이틀 화면의 Mod Manager 버튼은 별도 좌표에 그리거나 `OptionListingUtility`를 직접 패치하지 않는다. `IntegratedModManagerMod` 초기화에서 reflection으로 `Lilly.Framework.UI.MainMenuButtonRegistry.RegisterBefore`를 찾아 호출하고 대상 라벨로 `"Mods".Translate().ToString()`을 지정해 바닐라 Mods 옵션 바로 앞에 삽입한다. 런타임 reflection을 사용하므로 RegisterBefore가 없는 구버전 Framework에서도 기존 `Register` API로 fallback하여 LMM 로드를 유지하고 목록 끝에 버튼을 표시한다. `isVisible` 조건은 타이틀 화면(`ProgramState.Entry`, `Current.Game == null`)으로 제한한다. Framework가 기본 버튼 축소·열 폭·넘침 스크롤과 삽입 위치를 함께 관리한다. 대상 표시 라벨을 찾지 못한 경우 Framework는 버튼을 기본 목록 끝에 추가한다. `MainMenuDrawer.DoMainMenuControls` Harmony 패치는 게임 중(`ProgramState.Playing`) 오른쪽 링크 목록 아래에 표시하는 기존 버튼만 담당한다. Framework 의존성은 About.xml에 필수로 선언하고 프로젝트 빌드 시 `Lilly.Framework.dll`을 참조하되 배포 폴더에는 중복 복사하지 않는다. 게임 내 UI는 여러 `partial class IntegratedModManagerPage` 파일로 분리되어 있다. 기능을 수정할 때 단일 파일만 보고 구현을 추정하지 말고, 호출부·데이터 계산부·화면 렌더링부를 함께 확인한다.

### 2.2 Windows 데스크톱 앱

- 프로젝트: `Desktop/Lilly.ModManager.Desktop.csproj`
- 주요 구현 파일: `Desktop/Program.cs`, `Desktop/MainForm.Layout.cs` 및 관련 partial 파일
- 화면 구조: 왼쪽 카테고리/태그 탐색, 가운데 모드 목록, 오른쪽 선택 모드 정보.
- 게임 내 모드와 설정 및 프리셋 데이터를 공유한다. 공용 데이터 스키마나 저장 경로를 변경하면 양쪽의 읽기/쓰기 호환성을 확인한다.

### 2.3 실제 빌드 설정

| 대상 | 명령/스크립트 | 대상 프레임워크 | 산출물 |
|---|---|---|---|
| 게임 내 모드 | `build.bat` | `net10.0` | `Assemblies/Lilly.IntegratedModManager.dll` |
| Desktop EXE | `build-exe.bat` | `net8.0-windows` 프로젝트를 win-x64 단일 파일로 게시 | `Desktop/publish/win-x64/Lilly.ModManager.exe` |

두 스크립트 모두 **.NET SDK 10** 설치를 검사한다. 런타임만 설치되어 있는 것으로는 충분하지 않다.

게임 내 모드 프로젝트 `Source/Lilly.IntegratedModManager.csproj`의 참조는 현재 다음과 같다.

- `Assembly-CSharp.dll`: `$(GameRoot)\Assembly-CSharp.dll`
- `UnityStubs.dll`: `$(GameRoot)\UnityStubs.dll`
- Harmony: `$(GameRoot)\..\..\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll`

`GameRoot`의 기본값은 csproj 안의 `$(MSBuildProjectDirectory)\..\..\..`다. 설치 경로가 기본값과 맞지 않는 컴퓨터에서는 실제 파일 위치를 확인한 뒤 MSBuild 속성 `GameRoot`를 명시적으로 전달한다. 경로가 맞지 않는다고 Harmony Workshop ID나 상대 경로를 임의로 다른 위치로 바꾸지 않는다.

**RimWorld 1.7 참조 주의사항**
- 현재 csproj는 `UnityEngine.CoreModule.dll`을 참조하지 않는다. 해당 파일을 임의로 추가하거나 빌드 필수 파일이라고 가정하지 않는다.
- 현재 프로젝트의 Unity 참조는 `UnityStubs.dll`이다.
- Harmony 참조는 Workshop ID `2009463077`, 게임 버전 폴더 `1.7`, 파일 `Assemblies/0Harmony.dll`을 기준으로 한다.
- `Assembly-CSharp.dll` 및 Harmony 파일이 실제 지정 경로에 있는지 확인한다. 경로 오류를 해결할 때 사용자의 설치 경로를 추측하거나 고정 드라이브 문자로 하드코딩하지 않는다.

**build 스크립트 주의사항**
- `build.bat`는 게임 모드 DLL을 빌드하고 `Source/obj`, `Desktop/bin`, `Desktop/obj`를 정리한다.
- `build-exe.bat`는 Desktop EXE를 게시하는 스크립트다. 현재 파일의 정리 루틴 안에 특정 컴퓨터 경로(`G:\\SteamLibrary\\...\\Lilly.ModManager.exe`)를 실행하는 구문이 있으므로, 다른 컴퓨터에서 실행할 때 이 절대 경로를 확인한다. 해당 경로가 사용자 환경에 존재한다고 가정하지 않는다.
- 빌드 스크립트가 실제로 무엇을 지우고 실행하는지 확인하지 않고 실행하지 않는다.

## 3. 게임 내 모드 소스 파일 빠른 안내

요청한 기능과 관련된 파일을 먼저 찾을 때 아래 매핑을 참고한다. 실제 함수 이름과 호출 흐름은 매번 현재 파일에서 확인한다.

| 파일 | 주요 책임 |
|---|---|
| `IntegratedModManagerMod.cs` | 모드 진입, 초기화, 설정/ModSettings 관리 |
| `IntegratedModManagerPatches.cs` | 게임 중 오른쪽 링크 목록 아래의 Mod Manager 버튼을 렌더링한다. 타이틀 버튼 목록과 레이아웃은 Lilly Framework의 `MainMenuButtonRegistry`가 소유한다. |
| `IntegratedModManagerPage.cs` | 메인 페이지 상태, 필드, `DoWindowContents`, 상단 상태 영역 및 화면 배치 |
| `IntegratedModManagerPage.Rendering.cs` | 카테고리/태그/전체 모드 목록 행과 경고·태그 칩 렌더링 |
| `IntegratedModManagerPage.DetailsRendering.cs` | 오른쪽 모드 정보 패널, 상세 정보 및 워크숍 미리보기 |
| `IntegratedModManagerPage.Dependencies.cs` | 요구 모드/충돌/선행·후행 로드 관계, 로드 순서 검사, 오류 건수 및 오류 탐색 대상 계산 |
| `IntegratedModManagerPage.Selection.cs` | 단일/다중 선택, 키보드 탐색, 선택 모드 스크롤 |
| `IntegratedModManagerPage.FiltersAndDrag.cs` | 보이는 모드 목록 갱신, 검색/필터 반영, 드래그 이동 관련 흐름. 전체 검색과 전용 검색 범위에서 `About/PublishedFileId.txt`의 창작마당 ID도 검색한다. 태그 폴더 PackageId 목록/집합은 프레임 캐시를 사용하고, `FindModState`는 `modStatesByPackageId` 사전 인덱스를 사용하므로 상태 목록을 직접 변경하는 코드는 인덱스 재구축/갱신도 함께 처리한다. |
| `IntegratedModManagerPage.Search.cs` | 검색창, 검색 범위, 필터 UI |
| `IntegratedModManagerPage.Sidebar.cs` | 왼쪽 카테고리/태그 사이드바 |
| `IntegratedModManagerPage.TagsAndFolders.cs` | 태그와 태그 폴더 관련 처리 |
| `IntegratedModManagerPage.FolderManagement.cs` | 카테고리 폴더 관리 |
| `IntegratedModManagerPage.ModContextActions.cs` | 모드 우클릭 메뉴와 컨텍스트 동작 |
| `IntegratedModManagerPage.ModMetadata.cs` | 표시 이름 등 모드 메타데이터 처리 |
| `WorkshopPreviewGallery.cs` | Steam Workshop 미리보기 이미지 및 게시물 메타데이터 API 캐시. 상세 화면의 Workshop 설명문은 Steam API의 최신 본문을 우선 사용하고, API 실패 시 로컬 About.xml 설명으로 대체한다. |
| `IntegratedModManagerPage.Presets.cs` | 변경 적용/취소, 백업, 프리셋 데이터 생성 및 불러오기 |
| `ManagerApplyChangesDialog.cs` | 적용 전/후 활성 모드 목록 비교, 차이 탐색 및 적용 버튼 |
| `ManagerPresetLoadDialog.cs` | 프리셋/바닐라 목록 불러오기와 불러오기 전 비교 |
| `ManagerTranslation.cs` | RimWorld 번역 키 조회 |
| `ManagerUiMetrics.cs` | 게임 UI 스크롤바 등의 크기 측정 |

### 모드 미리보기의 고급 작업 버튼

- 상세 패널에는 동작하지 않는 '고급' 그룹 제목/버튼을 따로 표시하지 않는다. 구독 취소, Workshop 페이지, 모드 폴더, 웹사이트, 모드 옵션은 조건을 만족할 때 실제 동작하는 개별 버튼으로 바로 표시하고 펼치기/접기 상태를 만들지 않는다.
- Workshop 페이지 URL은 게시물 ID를 이용해 `https://steamcommunity.com/sharedfiles/filedetails/?id=...`로 생성하거나, `WorkshopUri`, `WorkshopUrl`, `WorkshopPage`, `SteamWorkshopUrl`처럼 Workshop 전용 메타데이터에서만 읽는다. 일반 `ModMetaData.Url`은 제작자 웹사이트 링크이므로 Workshop URL의 대체값으로 사용하지 않는다. `SourceUrl`도 Workshop 주소로 취급하지 않는다.
- Workshop 링크, 웹사이트 링크, 우클릭 메뉴가 동일한 구분을 사용해야 한다. `GetWorkshopItemId()`는 Workshop 전용 URL만 ID 파싱에 사용해 일반 웹사이트 주소를 잘못 해석하지 않는다.
- 개별 버튼의 표시 조건과 `GetDetailsContentHeight()`의 버튼 너비·순서·줄바꿈 계산은 동일하게 유지한다. 웹사이트 링크만 존재하는 모드도 웹사이트 버튼이 표시되어야 한다.
- 활성화/비활성화와 Workshop 업로드 버튼은 고급 작업과 별도 버튼으로 유지한다.

### Mod Options 좌표 주의

- `Mod.DoSettingsWindowContents(Rect inRect)`는 바닐라 `Dialog_ModSettings`에서 제목 영역 아래의 본문 사각형을 전달받는다. RimWorld 1.7에서는 `inRect.y`가 40px이다. 옵션 컨트롤을 `y = 0`으로 초기화하거나 `inRect.y`를 무시하면 첫 항목이 창 제목과 겹친다.
- 컨트롤 위치는 `inRect.x`, `inRect.y`, `inRect.width`, `inRect.height`를 기준으로 계산한다. 제목 높이를 다시 더하거나 빼지 않는다. 이 모드의 옵션 창처럼 콜백에서 직접 그리는 UI도 같은 원칙을 따른다.

메인 화면을 변경할 때는 보통 다음 흐름을 따라간다.

1. `IntegratedModManagerPage.cs`에서 상태 필드와 호출 위치를 확인한다.
2. 데이터 계산은 `Dependencies.cs`, 목록 갱신은 `FiltersAndDrag.cs`, 선택/스크롤은 `Selection.cs` 등 실제 책임 파일에서 확인한다.
3. 화면은 `Rendering.cs`, `DetailsRendering.cs`, `Search.cs`, `Sidebar.cs` 등에서 확인한다.
4. 적용/비교 관련 기능이면 `Presets.cs`, `ManagerApplyChangesDialog.cs`, 필요 시 `ManagerPresetLoadDialog.cs`의 생성자 오버로드와 호출부를 모두 확인한다.

### Steam Workshop 설명문 갱신

- 오른쪽 상세 패널의 Workshop 모드 설명문은 Steam의 `GetPublishedFileDetails` API에서 가져온 최신 `description` 값을 우선 표시한다.
- Steam API 응답은 비동기로 받으며 Workshop ID 기준으로 캐싱한다. 현재 캐시 갱신 간격은 2분이다.
- 응답 전 또는 요청 실패 시에는 `ModMetaData.Description`(로컬 About.xml 설명)을 fallback으로 사용한다. 따라서 Steam 본문과 로컬 About.xml 설명이 서로 다를 수 있다.
- 이 동작을 수정할 때 전체 구독 모드에 대해 매 프레임 요청하지 말고, 선택된 Workshop 모드만 요청하도록 유지한다.

### Steam Workshop 본문 업로드

- RimWorld 1.7 원본 `Verse.Steam.Workshop.SetWorkshopItemDataFrom`는 `creating == true`인 신규 항목 생성에서만 `SteamUGC.SetItemDescription`을 호출한다. 기존 항목 업데이트에서는 설명문이 빠질 수 있다.
- `WorkshopUpdateDescriptionPatch.cs`는 이 메서드의 Postfix에서 `creating == false`일 때 `WorkshopItemHook.Description`을 가져와 SteamUGC의 `SetItemDescription`을 호출한다. 이는 `SubmitItemUpdate` 호출 전에 실행되어야 한다.
- 이 패치는 Steamworks 어셈블리 및 `SetItemDescription` 메서드를 Reflection으로 찾으므로 게임 프로젝트에 Steamworks DLL 참조를 추가하지 않는다.
- 수정 시 신규 생성 경로에서 바닐라 설명문 설정을 중복 처리하지 않고, 업데이트 경로에서만 패치가 실행되는지 확인한다.

### 게임 중 메뉴 버튼

- 게임 중 메인 메뉴의 옵션 목록에 버튼을 추가할 때는 Lilly Framework 1.1.268 이상에서 `Lilly.Framework.UI.InGameMenuButtonRegistry.ExpandUpwardForRegisteredButtons = true`로 설정한 뒤, 현재 언어의 `"Save".Translate().ToString()` 라벨 바로 앞에 Mod Manager를 등록한다.
- Framework가 버튼 병합, 메뉴 열 너비, 등록 항목 높이만큼의 상단 확장과 기존 하단 정렬, 초과 목록 스크롤을 소유한다. 기본 하향 확장 동작은 유지되며 LMM만 상향 확장을 명시적으로 활성화한다. 기존 `MainMenuDrawer`에 별도 버튼을 그리는 코드는 구버전 Framework 호환 fallback으로만 남기고, Framework 등록 성공 시 표시하지 않는다.
- 타이틀 화면의 `MainMenuButtonRegistry`와 게임 중 메뉴의 `InGameMenuButtonRegistry`는 서로 독립적인 등록부다.

### Mod Options - Workshop 일괄 갱신

- 버튼은 게임 내 모드 옵션인 IntegratedModManagerMod.DoSettingsWindowContents에 둔다. Desktop EXE에는 추가하지 않는다.
- 대상은 로컬 모드 중 PackageId가 Lilly.로 시작하거나 About.xml 작성자 목록에 Lilly가 있는 모드다.
- 로컬 모드의 About/PublishedFileId.txt에서 Workshop ID를 읽고, 같은 ID를 가진 설치된 Workshop 사본의 modVersion과 로컬 사본의 modVersion을 비교한다.
- Workshop 사본을 설치하지 않았거나, 두 버전 중 하나가 숫자 버전으로 해석되지 않으면 비교할 수 없으므로 제외한다.
- 로컬 버전이 Workshop 사본보다 높은 경우만 업로드한다. Workshop의 더 높은 버전을 로컬의 낮은 버전으로 덮어쓰지 않는다.
- 업로드는 RimWorld 1.7의 Verse.Steam.Workshop.BakeAndUpload(ModMetaData)를 재사용한다. 여러 항목은 동시에 호출하지 않고 Workshop.OnItemSubmitted 완료 콜백마다 다음 항목을 시작한다.
- 후보 목록에서 PackageId, Workshop ID, 양쪽 버전을 먼저 보여주고 한 번의 명시적 확인 후 진행한다. 시작 실패 항목과 완료 콜백 수를 구분해 기록한다.
- Steam Workshop 상세 정보 API에는 modVersion 비교에 사용할 로컬 About.xml 버전이 제공되지 않으므로, 설치된 Workshop 사본이 없을 때 서버 버전을 추측하지 않는다.
- 업로드 성공 시 Steam 제출 결과의 `m_eResult == OK`와 I/O 실패 플래그를 확인한 뒤에만 Workshop ID별 마지막 업로드 `modVersion`을 ModSettings에 저장한다. 업로드 실패 또는 결과 판정 불가 시 기억값을 갱신하지 않는다.
- 마지막 업로드 버전은 Workshop ID 문자열을 키로 저장한다. 기존 설치 기록이 없으면 같은 ID의 설치된 Workshop 사본 버전을 기준값으로 한 번 저장한다. 기록과 Workshop 사본이 모두 없으면 업로드 여부를 알 수 없으므로 미업로드 경고를 만들지 않는다.
- 로컬 About.xml의 숫자 `modVersion`이 기억된 마지막 업로드 버전보다 높으면 게임 내 모드 목록 경고에서 `미업로드` 칩을 `필수 누락` 칩 바로 왼쪽에 표시한다. 툴팁에는 로컬 버전, 마지막 업로드 버전과 Workshop ID를 표시한다.

## 4. 사용자와 합의된 게임 UI/UX 규칙

다음은 기존 요구사항이다. 새 요청이 명시적으로 변경하지 않는 한 되돌리지 않는다.

- 기본 카테고리 의미/표시는 선행 모드, 핵심 모드, 일반 모드, 후순위 모드다.
- 기본 폴더는 `미분류`다. 모드의 식별 기준은 이름이 아니라 `PackageId`다.
- Core 및 공식 DLC는 보호 대상이다. 일반 모드처럼 이동/비활성화할 수 있게 변경하지 않는다.
- 카테고리 활성 상태와 개별 모드 활성 상태를 함께 고려해 최종 활성 상태를 결정한다.
- 메인 화면은 전체 화면 구성, 왼쪽 카테고리/태그 영역, 모드 목록, 오른쪽 정보 패널의 배치를 유지한다.
- 목록은 스프레드시트/표가 아니라 행 단위 선택 UI다. 여러 모드 선택, 키보드 탐색, 드래그 정렬 기능을 기존 동작과 함께 보존한다.
- 행은 교차 배경색을 사용한다. 모드에 사용자가 지정한 색이 있다면 해당 행 색을 적용한다.
- 태그 칩은 모드 이름 오른쪽에 한 줄로 정렬한다. 태그 색은 사용자 지정값을 유지하고 글자색은 배경 대비에 맞춰 자동 선택한다.
- 경고 칩과 사용자 태그 칩은 다른 목적이다. 모드 전체 정보 툴팁을 행에 추가하지 않는다. 태그 칩 자체의 이름/오버플로 툴팁은 기존 구현을 보존한다.
- 텍스트 복사가 필요한 오른쪽 모드 정보 패널은 드래그 선택 및 Ctrl+C가 가능해야 한다. 현재 구현은 `GUI.TextArea`를 이용하고 반환된 새 텍스트 값은 저장하지 않는 방식이다. 이 영역을 수정할 때 선택/복사와 메타데이터 비변경 동작을 모두 확인한다.
- 상세 정보의 링크/버튼을 선택 가능한 일반 텍스트로 바꾸거나, 반대로 선택 텍스트를 버튼처럼 동작하게 만들지 않는다.
- 사용자가 말하지 않은 UX 변경, 자동 팝업, 툴팁, 강제 선택, 자동 정렬 등을 임의로 추가하지 않는다.

## 5. 게임 내 오류 표시 및 비교 탐색 — 현재 구현 기준 (2026-12-02)

이 절은 현재 `main`의 소스 코드에 반영된 내용이다. 게임 내 실제 실행 테스트까지 완료했다는 의미는 아니다.

### 5.1 모드 행 경고와 오류 분류

- 모드 행 경고 칩은 필수 모드 누락, 활성 충돌, 로드 순서 문제, 버전 요구 불일치, 현재 게임보다 낮은 게임 버전 지원 등을 구분한다.
- `GetModRowIssue()`는 활성 모드에 대해 요구사항을 검사하고, 누락 요구사항 중 버전 요구는 `Version`, 그 외는 `RequiredMod`로 분류한다.
- 로드 순서 오류 대상은 활성 구성의 `LoadAfter`/의존 요구 및 `LoadBefore` 제약을 비교해 `loadOrderIssuePackageIds`에 저장한다.
- 오류 카운터는 현재 목록 검색어나 화면 필터가 아니라 전체 설치 모드/관리자 활성 상태를 기준으로 재계산한다.
- 충돌 건수에는 활성 `ModIncompatibility` 충돌 모드 수와 동일 `PackageId`를 가진 설치 모드 그룹 수가 포함된다.
- `Verse.Log.Error`의 `Tried loading mod with the same packageId multiple times` 메시지만 Warning으로 재분류한다. 원본 인자의 PackageId와 설치 경로를 보존하며, 동일 진단은 세션당 한 번만 기록한다. RimWorld의 중복 로딩 처리 자체는 변경하지 않는다.

### 5.2 메인창 상단 오류 버튼

메인창 상단에서 아래 네 항목은 텍스트 상태 표시가 아니라 건수를 포함한 클릭 가능한 버튼이다.

1. 필수 누락
2. 충돌
3. 로드 순서
4. 버전 불일치

버튼을 클릭할 때마다 해당 오류 유형의 다음 대상 모드를 순환한다. 다른 카테고리/폴더에 있는 모드도 찾을 수 있도록 전체 모드 보기로 전환하고, 검색어와 일반 필터를 해제한 뒤 대상 모드를 선택하고 가운데 목록을 스크롤한다. 나머지 게임 버전 낮음/활성 모드/선택 모드 요약은 기존처럼 텍스트로 남아 있다.

오류 탐색 대상은 `RebuildLoadOrderIssueIds()`가 오류 카운터를 갱신한 뒤 `RebuildIssueNavigationTargets()`에서 다시 만든다. 오류 계산 또는 목록 갱신 시점을 바꾸면 카운터와 탐색 대상 목록이 함께 갱신되는지 확인한다.

### 5.3 적용 비교창 상단 오류 버튼

- `ManagerApplyChangesDialog` 제목 오른쪽에 동일한 네 오류 유형별 건수 버튼을 표시할 수 있다.
- 이 데이터는 메인 화면의 현재 오류 탐색 대상 PackageId와 카운터를 `IssueNavigationData`로 전달한다.
- 버튼 클릭 시 대상 모드를 적용 후 목록에서 찾고, 없으면 적용 전 목록에서 찾는다. 해당 행으로 스크롤하고 초록색 테두리로 강조한다.
- 같은 유형의 버튼을 다시 누르면 다음 대상 모드로 순환한다.
- 상단 버튼은 메인 화면 `DrawTopStatus`와 같은 시각 규칙을 사용한다. 오류 색상은 강조색으로만 사용하고 배경은 강조색 RGB의 30% 어두운 색으로 만든다. 활성 버튼 글자는 흰색, 비활성 버튼은 어두운 회색 배경과 회색 글자로 표시한다. 버튼 전체에 강조색을 `GUI.color`로 적용해 글자까지 물들이지 않는다.
- 이 오류 탐색 데이터는 현재 `IntegratedModManagerPage.Presets.cs`의 **Apply 변경 비교창** 생성 시 전달된다. 프리셋 불러오기 비교창 등 다른 생성자 오버로드가 자동으로 같은 버튼을 표시한다고 가정하지 않는다. 다른 비교창에도 추가하려면 해당 호출부에서 데이터 전달 여부를 별도로 확인한다.

### 5.4 오류 건수/탐색 대상의 정합성 주의

현재 충돌 카운터는 활성 충돌 모드 수에 중복 PackageId 그룹 수를 더한다. 탐색 대상 리스트는 PackageId 기준으로 중복 제거한다. 동일 PackageId가 활성 충돌이면서 중복 그룹에도 해당하면 **표시 건수와 실제 순환 대상 수가 달라질 가능성**이 있다. 충돌 수 계산을 바꾸거나 오류 버튼의 건수/순환 대상을 개선할 때 이 부분을 먼저 검토한다. 사용자가 요청하지 않았다면 기존 집계 의미를 임의로 변경하지 않는다.

### 5.5 비교창의 기존 차이 탐색

- 비교창에는 이전/다음 차이, 추가, 삭제, 순서 차이 탐색 버튼이 있다.
- 탐색은 별도 커서만을 기준으로 삼지 않고 현재 해당 목록의 스크롤 위치에서 다음 대상을 찾는 방식으로 구성되어 있다. 사용자가 목록을 직접 스크롤한 뒤에도 탐색이 이어져야 한다.
- 좌우 비교 목록은 동일 PackageId의 반대쪽 행으로 연동 스크롤한다. 행 클릭뿐 아니라 이전/다음 차이·추가·삭제·순서 차이 탐색 버튼으로 한쪽 목록이 이동할 때도 반대편에 같은 PackageId가 존재하면 해당 행이 보이도록 함께 스크롤한다.
- 이전/다음 삭제 탐색은 대상 모드가 적용 후 목록에 없으므로, 적용 전 목록에서 가장 가까운 공통 모드를 찾아 적용 후 목록도 해당 행으로 스크롤한다. 공통 모드가 하나도 없으면 대상 순번에 가까운 적용 후 행으로 이동한다. 이전/다음 추가 탐색은 적용 전 목록에 대상 모드가 없으므로 기존처럼 적용 후 목록만 이동한다.
- 오류 탐색 기능을 변경할 때 기존 추가/삭제/순서 차이 탐색과 혼동하거나 제거하지 않는다.

## 6. Desktop EXE 진행 상태 (기존 구현 기록, 2026-11-23 기준)

이 절의 완료 표시는 코드 반영 여부다. EXE의 최신 파일과 실제 Windows 실행 환경을 다시 확인하지 않고 완료/테스트 상태를 추정하지 않는다.

### 반영된 사항

- **초기 레이아웃 표시:** 폼을 처음에는 투명하게 두고, `Shown` 단계에서 좌우 SplitContainer의 최소 크기와 분할 위치를 설정한 뒤 표시한다. 초기 모드 스캔은 백그라운드 `Task.Run`으로 실행하고 로딩 안내 행을 표시한다.
- **상단 필터:** 상태·설치 위치·문제 유형 필터는 `CheckedFilterButton` 기반 항목별 다중 체크 방식이다. 사용되지 않던 카테고리/태그 ComboBox 필드는 제거했다.
- **옵션 위치:** 신규 모드 자동 태그와 버전 변경 자동 태그 설정은 메인 툴바에서 제거되어 별도 `OpenOptionsDialog()` 안에서 관리된다.
- **모드 행 툴팁:** 행 전체/모드 이름의 상세 정보 툴팁은 제거했다. 태그 칩 이름 및 태그 전체 목록 툴팁은 기존 UX대로 유지한다.
- **사용자 체크 고정:** 모드 우클릭 메뉴에 `체크 고정` / `체크 고정 해제`가 있다. 고정 목록은 RimWorld 공용 ModSettings와 분리된 `ConfigRoot/LillyModManagerDesktopPins.txt`에 저장한다. Core/DLC는 고정 대상에서 제외한다.
- **게임 버전 판정:** Version.txt를 공통 파서로 읽고 파일이 없을 때 `Data/Core/About/About.xml`의 `modVersion`을 보조로 사용한다. 현재 게임보다 낮은 버전만 지원하는 경우에만 `게임 버전 낮음`으로 분류한다.
- **태그 편집 창:** 우클릭 메뉴에서 별도 태그 편집 창을 열며, 다중 모드 선택 시 공통 태그를 체크한다. 창을 닫지 않고 새 태그를 추가할 수 있다.
- **태그 색상 편집기:** 게임의 `ManagerColorPickerControl`과 같은 전용 색상 편집 창을 사용한다. HSV 휠/밝기 조절, 기본 팔레트, HEX/RGB 입력, 랜덤 색상 기능을 제공한다.
- **모드 행 태그 칩:** 사용자 태그 배경색은 사용자 지정값이며 글자색은 WCAG 상대 휘도 기준으로 검정/흰색 중 대비가 높은 쪽을 사용한다.
- **오류 경고 칩:** 필수 누락, 충돌, 로드 순서, 버전 불일치, 게임 버전 낮음 경고를 구분한다. 공간이 부족하면 경고를 우선하고 나머지는 `…` 및 툴팁으로 확인한다.
- **호환성 정보:** About.xml의 `incompatibleWith`를 읽어 활성 충돌 경고를 표시한다. `supportedVersions`가 현재 버전과 단순히 다르다는 이유만으로 버전 불일치로 처리하지 않는다.

### Desktop의 알려진 정합성 주의 및 테스트 항목

- 게임 내 `GetModRowIssue()`는 내부 `ModRequirement` 유형을 이용해 종속 모드의 버전 요구 문제를 구분한다. Desktop의 독립 XML 판독기는 이 내부 객체를 사용하지 않으므로 이 세부 판정은 별도 검증이 필요하다. 확인되지 않은 메타데이터를 추측해 표시하지 않는다.
- Windows에서 `build-exe.bat`로 .NET SDK 10 빌드 및 EXE 실행을 확인한다.
- 감지한 게임 버전이 실제 `Version.txt`와 일치하는지 확인한다.
- 체크 고정/해제와 앱 재시작 후 유지, 카테고리·태그·폴더 일괄 비활성화 시 고정 모드 보호를 확인한다.
- 태그 편집 창의 다중 모드 공통 체크, 태그 생성/지정/해제 및 색상 편집기의 HSV/팔레트/HEX/RGB/랜덤 입력을 확인한다.
- 좁은 모드 행에 여러 경고와 사용자 태그가 함께 있을 때 경고 순서와 오버플로 표시를 확인한다.
- 2026-11-23 당시 Windows GitHub Actions Desktop app build **run #32**에서 커밋 `a38d519f23eec269bc46a27d132bc2aace5269cf`의 .NET 10 게시가 성공한 기록이 있다. 이는 그 시점의 Desktop 빌드 결과일 뿐, 이후 변경된 코드의 현재 빌드를 보장하지 않는다.

## 7. 변경·빌드·커밋 작업 규칙

1. 먼저 기본 브랜치, 최신 커밋, 변경 대상 파일의 최신 내용을 확인한다. GitHub 파일을 덮어쓸 때는 방금 읽은 파일 SHA를 사용한다.
2. 요청 대상이 게임 내 UI인지 Desktop인지 명확히 구분한다.
3. 관련 파일 하나만 보고 고치지 않는다. 호출부, 데이터를 계산하는 코드, 렌더링 코드, 관련 다이얼로그 생성자 오버로드를 같이 확인한다.
4. 사용자가 요청하지 않은 기능/동작/파일 구조를 제거하거나 재설계하지 않는다.
5. C# 변경 후 가능한 경우 해당 프로젝트를 빌드한다. 게임 내 모드 변경에는 `build.bat`, Desktop 변경에는 `build-exe.bat` 또는 실제 프로젝트에 맞는 dotnet 명령을 사용한다.
6. 사용 환경이나 도구 제약으로 빌드하지 못하면 **빌드하지 못한 이유와 검증하지 못한 범위**를 명시한다. 정적 코드 확인을 실제 빌드 성공이라고 표현하지 않는다.
7. 코드 변경 커밋은 논리적 단위로 작성한다. 여러 파일을 연속으로 수정할 때 같은 파일에 대한 업데이트는 순차 처리하고, 매번 최신 SHA를 사용한다.
8. 사용자의 기존 버전 관리 합의에 따라 코드 변경 시 `CHANGELOG.txt` 기록과 마이너 버전 +0.1 규칙을 확인한다. Major 버전 변경은 사용자가 요청한 경우에만 한다. 문서만 수정하는 커밋은 게임 모드 버전을 불필요하게 올리지 않는다.
9. 문서화할 때 완료/테스트 여부를 분리한다. 구현된 코드, 빌드 통과, 게임 내 실행 검증은 서로 다른 상태다.
10. 커밋 후 파일을 다시 읽어 실제 저장 내용을 확인하고, 변경 파일 링크와 커밋 링크를 제공한다.

### 완료 보고 형식

- 수정한 파일 및 핵심 변경 사항
- 빌드 성공/실패/미실행 여부
- 게임 또는 EXE 실제 실행 테스트 여부
- 커밋 SHA 및 GitHub 링크

## 8. 새 AI 세션의 시작 절차

1. 이 파일 `AI_WORK_GUIDE.md`를 읽고 게임 내 모드와 Desktop EXE 중 현재 요청의 대상을 구분한다.
2. `README.md`와 `CHANGELOG.txt`를 읽어 프로젝트 개요와 최근 변경을 확인한다.
3. GitHub `main`의 최신 커밋 및 변경 대상 소스 파일을 읽는다. 이전 대화의 커밋 SHA나 요약만으로 최신 상태를 단정하지 않는다.
4. 현재 소스에서 요청한 기능의 진입점, 데이터 계산, 화면 렌더링, 호출부를 추적한다.
5. 해당 작업에 필요한 프로젝트만 수정하고, 기존 기능과 사용자가 명시한 조건을 유지한다.
6. 가능한 빌드/테스트를 실행하고 실제 수행한 범위만 보고한다.
7. 작업 후 문서/CHANGELOG/버전 규칙을 확인하고 커밋 및 파일 링크를 보고한다.

참고: 현재 저장소 루트에 `수정할거.txt` 파일이 있다고 가정하지 않는다. 새 요구사항이나 추가 지시 파일이 실제로 존재하는 경우에만 읽는다.

## 9. 공통 주의사항

- README는 기능 설명 자료이며, 현재 코드의 구현 여부를 증명하지 않는다.
- 이 문서의 상태 기록은 나중에 오래될 수 있다. 매 세션마다 실제 소스와 대조하고 이미 구현된 기능을 중복 구현하지 않는다.
- 게임 내 모드와 Desktop은 UI, 타깃 프레임워크, 빌드 방식이 다르다. 한쪽 구현을 다른 쪽에서 그대로 사용할 수 있다고 가정하지 않는다.
- RimWorld 내부 API와 Harmony 시그니처는 게임 버전 및 참조 어셈블리에 따라 달라질 수 있다. 컴파일/런타임 오류가 있으면 실제 1.7 참조 어셈블리의 타입·메서드 시그니처를 확인한다.
- 알 수 없는 API, 타입, 메서드, 번역 키, 파일 경로를 만들어내지 않는다. 필요하면 소스/어셈블리에서 확인하고, 확인되지 않은 것은 미확인이라고 기록한다.

### Mod content filter performance

- `ModContentFilter` checks Harmony, XML Patch, and Def presence independently. Requesting one filter must not trigger scans for the other categories.
- Cache each category's result and scanned-state separately by PackageId and mod root.
- Def presence is an existence check, not a count: lazily enumerate `Defs` directories and XML files, inspect only direct children of each XML root, and stop at the first element ending in `Def` or `Defs`.
- Use `XmlReader` for the Def existence check rather than loading full XML documents into `XmlDocument`. Do not materialize all recursive directory/file paths into arrays when the scan can return early.

### Workshop 미업로드 목록 필터

- 마지막 업로드 버전보다 로컬 modVersion이 높은 모드는 모드창 상단 검색 필터의 `미업로드`로 찾는다. 이 체크 항목은 `필수 누락` 바로 왼쪽에 둔다.
- `미업로드`를 켜면 업로드가 필요한 로컬 모드만 표시된다. 다른 필터와 함께 사용할 때는 기존 AND/OR 선택을 따른다.
- 목록 필터는 조회 기능이다. 실제 업로드는 모드 옵션의 Workshop 일괄 갱신 기능에서 별도로 수행한다.
