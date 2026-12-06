# MyTube

Windows 데스크톱용 **YouTube 호스트 앱**입니다. 전용 WebView2 프로필로 YouTube를 통째로 감싸 하나의 앱처럼 쓰고, 재생 중인(비보호) 동영상 녹화·탭 브라우징·다크 테마·확장 설치 등을 지원합니다.

> **개발 환경:** Visual Studio 2022 · .NET 9.0 · C# · Windows Forms
> **DPI:** PerMonitorV2 (런타임 DPI 변경 대응)

---

## 주요 기능

### 🎬 YouTube 호스팅
- **전용 `userDataFolder`** 로 YouTube를 로드해, 앱 자체 프로필에 **로그인 상태가 유지**됩니다.
- WebView2(Chromium/Edge) 기반이라 일반 브라우저와 동일한 재생 환경을 제공합니다.

### 🗂 다중 탭 브라우징
- 상단 탭 바에서 여러 탭을 열고 전환할 수 있습니다(`＋` 버튼 / `Ctrl+T`).
- **주소줄**에 현재 선택된 탭의 URL이 표시되며, 직접 입력 후 `Go`/`Enter`로 이동합니다.
- 탭별로 독립된 WebView를 사용합니다.

### ⏺ 동영상 녹화 (MediaRecorder)
- 재생 중인 `<video>` 를 **`captureStream()` + `MediaRecorder`** 로 캡처해 `.webm` 으로 저장합니다.
- **대기(Arm) 방식:** 녹화 버튼을 눌렀을 때 아직 재생 전이면 "재생 대기" 상태로 있다가, **본편 영상이 재생되는 순간** 자동으로 녹화를 시작합니다.
- **목록 미리보기 제외:** 썸네일 마우스오버로 재생되는 인라인 미리보기는 녹화 대상에서 걸러냅니다.
- **일시정지 연동:** 영상을 일시정지하면 녹화도 멈추고, 다시 재생하면 **이어서** 녹화됩니다(경과 시간도 일시정지 구간 제외).
- **백그라운드 탭 녹화:** 녹화/대기 중인 탭은 비활성이어도 재생·녹화가 계속됩니다.
- **제목 자동 파일명:** 저장 시 영상 제목을 파일명으로 사용하며, **이모지 제거 · 중복 단어 제거 · 금지문자 정리**를 적용합니다.
- **MP4 자동 변환(선택):** 설정에서 켜면 `FFmpeg.AutoGen` 으로 앱 내부에서 `.webm → .mp4`(H.264/AAC) 변환합니다. (외부 ffmpeg 실행 파일 불필요)

### 🔍 녹화 가능 여부 자동 판별
현재 영상이 녹화 가능한지 주기적으로 점검해 불가하면 **녹화 버튼을 비활성화하고 사유를 안내**합니다.

| 판별 | 안내 |
|------|------|
| DRM 보호(Netflix 등, EME/Widevine) | `⚠ DRM 보호 콘텐츠라 녹화할 수 없습니다.` |
| 보호된 영상(캔버스 캡처 차단) | `⚠ 보호된 영상이라 녹화할 수 없습니다.` |
| 캡처 미지원 | `⚠ 이 영상은 캡처를 지원하지 않습니다.` |

> 이 기능은 녹화 불가를 **안내/차단**할 뿐이며, DRM을 우회하지 않습니다.

### ▶ 재생 모드 (보기 → 재생)
라디오 방식으로 하나만 선택하며 설정이 보존됩니다.

| 모드 | 현재 영상이 끝나면 |
|------|------------------|
| 유튜브 방식 | 간섭 없음(플레이리스트면 다음 영상 재생) |
| **단일 재생**(기본) | 다음으로 넘어가지 않음(끝 직전 일시정지) |
| 단일 연속 재생 | 현재 영상을 처음부터 **반복 재생** |

### 🌙 다크 테마
- 메뉴 · 툴바 · 탭 · 설정 창까지 일관된 다크 팔레트를 적용합니다.
- **제목표시줄까지** 다크로 그립니다(DWM immersive dark mode).
- 선택 상태가 **보존**되어 다음 실행에도 유지됩니다.

### 🧩 확장(Extension) 관리
- 확장 관리 창에서 **압축 해제된 확장**을 설치할 수 있습니다.
- **Edge / Chrome에서 가져오기:** 설치된 확장의 `manifest.json` 을 읽어 목록을 나열하고, 선택해 가져옵니다.

### 🔔 알림 · 기타
- 녹화/변환 완료 시 **Windows 네이티브 토스트 알림**(트레이 아이콘, 알림 센터 연동).
- 시작 시 **스플래시 화면**으로 로딩을 안내합니다.
- 전용 **앱 아이콘**(창/작업표시줄/실행 파일).

---

## ⌨ 키보드 단축키

| 단축키 | 기능 |
|--------|------|
| `Ctrl` + `R` | 녹화 시작 / 중지 |
| `F5` | 새로고침 |
| `Ctrl` + `F` | 페이지 내 찾기 |
| `Alt` + `←` / `→` | 뒤로 / 앞으로 |
| `Ctrl` + `T` | 새 탭 |
| `Ctrl` + `W` / `Ctrl` + `F4` | 현재 탭 닫기 |
| `Ctrl` + `PgUp` / `PgDown` | 이전 탭 / 다음 탭 |
| `f` | 전체 화면 토글(앱 프레임 숨김 + 플레이어 전체 화면) |
| `Esc` | 전체 화면 해제 |

> 유튜브 화면(WebView)·주소줄 어디에 포커스가 있어도 동작합니다. 단, `f`는 검색창 등 입력 중에는 글자 입력으로 처리됩니다.

---

## 🛠 기술 스택

- **.NET 9.0** (`net9.0-windows`), **Windows Forms**, **C#**
- **Microsoft.Web.WebView2** `1.0.4370.26`
- **FFmpeg.AutoGen** `7.1.1` (in-process WebM→MP4 트랜스코딩)
- DWM API(다크 제목표시줄), `System.Text.Json`(설정/매니페스트)

---

## 📁 프로젝트 구조

```
mytube/
├─ MyTube.sln
├─ README.md
├─ lib/                      # FFmpeg 네이티브 DLL (빌드 시 ffmpeg\bin 으로 복사)
└─ src/
   ├─ Program.cs             # 진입점, 스플래시 표시
   ├─ MainForm.cs / .Designer.cs  # 메인 창: 메뉴·탭·주소줄·단축키·전체 화면
   ├─ BrowserTab.cs          # 탭 1개(WebView + 녹화 도구 모음), 녹화/재생제어/단축키 주입
   ├─ AppSettings.cs         # 설정 저장/복원(%LOCALAPPDATA%\MyTube\settings.json)
   ├─ SettingsForm.cs        # 설정 창(저장 디렉터리, MP4 변환)
   ├─ ExtensionsForm.cs      # 확장 관리
   ├─ ImportExtensionsForm.cs# Edge/Chrome 확장 가져오기
   ├─ Mp4Transcoder.cs       # FFmpeg.AutoGen 기반 WebM→MP4 변환
   ├─ FfmpegHelper.cs        # FFmpeg 바이너리 경로 등록
   ├─ WindowsToast.cs        # Windows 토스트 알림(NotifyIcon)
   ├─ SplashForm.cs          # 로딩 스플래시
   ├─ Theme.cs / WindowTheme.cs  # 다크 팔레트·렌더러, 다크 제목표시줄
   ├─ AppIcon.cs / app.ico   # 앱 아이콘
   └─ DpiTest.cs             # DPI 변경 라운드트립 테스트 유틸
```

### 설정 저장 위치
- 설정: `%LOCALAPPDATA%\MyTube\settings.json` (다크 테마, 저장 디렉터리, MP4 변환, 재생 모드)
- WebView2 프로필: `%LOCALAPPDATA%\MyTube\WebView2`

---

## 🚀 빌드 & 실행

### 요구 사항
- Windows 10/11
- .NET 9.0 SDK (빌드) / .NET Desktop Runtime (실행)
- **Microsoft Edge WebView2 Runtime** (대부분의 Windows에 기본 설치됨)

### Visual Studio 2022
1. `MyTube.sln` 열기
2. `F5`(디버그) 또는 `Ctrl+F5`(실행)

### CLI
```bash
cd src
dotnet build            # 빌드 (lib\*.dll → ffmpeg\bin 자동 복사)
dotnet run              # 실행
```

---

## ⚖ 참고 / 주의

- **DRM 보호 콘텐츠(Netflix, Disney+ 등)는 녹화되지 않습니다.** 보호된 미디어 경로로 인해 캡처가 차단되며, 앱은 이를 감지해 녹화를 막습니다.
- DRM 등 기술적 보호조치의 **우회는 법(한국 저작권법, 미국 DMCA 등)으로 금지**되어 있으며, 본 프로젝트는 이를 우회하지 않습니다.
- 녹화 기능은 **본인에게 권리가 있거나 허용된 비보호 콘텐츠**에 한해 사용하세요.
