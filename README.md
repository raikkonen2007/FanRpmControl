<h1 align="center">FanRpmControl</h1>

<p align="center">ASUS TUF 노트북 쿨링팬을 <b>100 RPM 단위</b>로 조절하는 Windows용 팬 컨트롤러<br><i>목표 RPM을 정하면, 실제 RPM을 읽어 가며 팬 출력을 자동으로 맞춥니다.</i></p>

<p align="center">
  <a href="/FanRpmControl.zip?raw=true"><img src="https://img.shields.io/badge/Download-FanRpmControl-green.svg?style=flat&logo=download" alt="Download"/></a>
  <a href="https://github.com/raikkonen2007/FanRpmControl/releases/latest"><img src="https://img.shields.io/github/v/release/raikkonen2007/FanRpmControl?style=flat" alt="Release"/></a>
  <a href="https://github.com/raikkonen2007/FanRpmControl/actions/workflows/build.yml"><img src="https://github.com/raikkonen2007/FanRpmControl/actions/workflows/build.yml/badge.svg" alt="Build"/></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?style=flat&logo=windows" alt="Platform"/>
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat&logo=dotnet" alt=".NET 8"/>
</p>

---

## 목차

- [주요 기능](#주요-기능)
- [설치 및 제거](#설치-및-제거)
- [사용법](#사용법)
- [안전장치](#안전장치)
- [하드웨어 호환성](#하드웨어-호환성)
- [설정](#설정)
- [FAQ](#faq)
- [빌드 및 배포](#빌드-및-배포)
- [사용한 구성 요소](#사용한-구성-요소)

## 주요 기능

- **100 RPM 단위 목표 설정**: 슬라이더, 숫자 입력, ±100 버튼, 단축키, 트레이 휠로 조절
- **피드백 제어**: 실제 RPM을 1초마다 읽어 팬 출력을 보정하고, 목표 ±50 RPM 안으로 수렴
- **캘리브레이션**: 약 1분 동안 출력별 RPM을 측정해서 조절 범위와 반응 속도를 최적화
- **센서 모니터링**: 팬별 RPM, CPU·그래픽카드·배터리 온도
- **트레이 상주**: 아이콘에 현재 RPM(÷100)을 숫자로 표시하고, 상태를 색으로 구분
- **과열·센서 오류 보호**: 위험하면 노트북 기본 제어로 자동 복귀
- **데모 모드**: `--demo`로 하드웨어를 건드리지 않고 UI 미리보기
- **진단 도구**: 드라이버·ACPI 응답을 한 번에 수집해서 클립보드로 복사
- 단일 실행파일, 설치 불필요, 낮은 리소스 사용

## 설치 및 제거

### 설치

1. 아래 중 하나를 받습니다.
   - **[`FanRpmControl.zip`](/FanRpmControl.zip?raw=true)** (약 100KB): 저장소에 있는 최신 빌드입니다. [.NET 8 데스크톱 런타임](https://dotnet.microsoft.com/download/dotnet/8.0)이 필요합니다. 런타임이 없으면 처음 실행할 때 Windows가 설치 링크를 띄웁니다.
   - **[Releases](https://github.com/raikkonen2007/FanRpmControl/releases/latest)**: 버전별 배포판입니다. 설치 없이 실행되는 `…-win-x64.zip`(약 66MB)도 여기서 받을 수 있습니다.
2. 원하는 폴더에 압축을 풉니다.
3. `FanRpmControl.exe`를 실행합니다. 관리자 권한 요청(UAC)이 뜨면 허용하세요.

> **참고:** 서명되지 않은 실행파일이라 처음 실행할 때 "Windows의 PC 보호" 창이 뜰 수 있습니다. **추가 정보 → 실행**을 누르세요.

**필요한 것:** Windows 10/11 64비트, **ASUS System Control Interface** 드라이버 (MyASUS 또는 Armoury Crate와 함께 설치됨)

### 제거

포터블 프로그램이므로 폴더를 지우면 됩니다.

> **참고:** "Windows 시작 시 실행"을 켰다면, 먼저 프로그램에서 체크를 해제하거나 작업 스케줄러에서 `FanRpmControl` 작업을 삭제하세요. 설정은 `%AppData%\FanRpmControl`에 있습니다.

## 사용법

1. 처음 실행하면 **캘리브레이션 실행**을 한 번 눌러 주세요. 측정에 약 1분 걸립니다.
2. 제어 방식에서 **고정 RPM**을 고르고 목표값을 정합니다.
3. 창을 닫아도 트레이에서 계속 동작합니다. 트레이 아이콘을 클릭하면 창이 다시 열립니다.

| 동작 | 기능 |
|---|---|
| 트레이 아이콘 위에서 마우스 휠 | ±100 RPM |
| `Ctrl+Alt+↑` / `Ctrl+Alt+↓` | ±100 RPM (누르고 있으면 반복) |
| `Ctrl+Alt+A` | 고정 RPM ↔ 자동 전환 |
| 트레이 아이콘 클릭 | 창 열기 |

<details>
<summary>트레이 아이콘 색상</summary>

| 색 | 의미 |
|---|---|
| 흰색 | 고정 RPM 동작 중 |
| 하늘색 | 자동 (노트북 기본 제어) |
| 노란색 | 방금 바꾼 목표값 (1.5초 표시) |
| 주황색 | 과열 보호 또는 센서 오류 |
| 보라색 | 캘리브레이션 중 |

</details>

## 안전장치

- CPU 또는 GPU가 **90℃ 이상**이면 노트북 기본 제어로 넘기고, **80℃ 미만**이 되면 목표 RPM으로 복귀합니다. 기준 온도는 창에서 바꿀 수 있습니다.
- **CPU 온도를 읽을 수 없거나**, 출력을 높여도 **RPM이 0으로 유지되면** 수동 제어를 막고 자동 모드로 되돌립니다.
- 종료, 오류, 로그오프, 절전에 들어갈 때 자동 모드로 되돌리고, 절전에서 깨어나면 다시 적용합니다.

> **주의:** 작업 관리자로 강제 종료하면 팬이 마지막 설정에 머무를 수 있습니다. 이때는 프로그램을 다시 켰다가 정상 종료하거나 재부팅하세요.

## 하드웨어 호환성

FanRpmControl은 ASUS 드라이버에 포함된 `AsusWinIO64.dll`로 팬을 제어합니다. 이 DLL이 정상적으로 응답하는 기종에서만 동작하며, **모든 ASUS 노트북에서 동작하지는 않습니다.**

동작하지 않으면 창의 **진단 정보 복사**를 눌러 결과를 [Issues](https://github.com/raikkonen2007/FanRpmControl/issues)에 남겨 주세요. 진단에는 다음 항목이 포함됩니다.

- `AsusWinIO64.dll` 경로, 버전, 응답 값
- ATKACPI 팬 RPM, 온도, 팬 모드, 팬 커브 지원 여부
- ASUS 관련 서비스 상태

## 설정

과열 보호 온도와 GPU 감시는 창에서 바로 바꿀 수 있습니다. 그 밖의 항목은 `%AppData%\FanRpmControl\config.json`에서 수정합니다.

| 항목 | 기본값 | 설명 |
|---|---|---|
| `StepRpm` | 100 | 한 번 조작할 때 바뀌는 RPM |
| `HighTempC` / `ResumeTempC` | 90 / 80 | 과열 보호 진입 / 복귀 온도 |
| `MonitorGpuTemp` | true | NVIDIA GPU 온도 감시 |

## FAQ

<details>
<summary>"AsusWinIO64.dll을 찾지 못했습니다"라고 나와요</summary>

MyASUS나 Armoury Crate를 설치하면 ASUS System Control Interface 드라이버가 함께 설치됩니다. 또는 DLL을 exe와 같은 폴더에 두세요.
</details>

<details>
<summary>팬 RPM이 0이고 "센서 오류"가 떠요</summary>

드라이버가 응답하지 않는 상태입니다. 안전을 위해 수동 제어가 막혀 있고, 팬은 노트북 기본 제어로 동작합니다. [하드웨어 호환성](#하드웨어-호환성)을 참고해 진단 정보를 남겨 주세요.
</details>

<details>
<summary>배터리 온도가 "지원 안 됨"으로 나와요</summary>

Windows 배터리 드라이버가 온도를 제공하지 않는 기종입니다. 배터리 온도는 표시용이며 과열 보호에는 쓰지 않습니다.
</details>

<details>
<summary>배터리 사용 시간이 줄었어요</summary>

GPU 온도를 감시하면 절전 중인 그래픽카드가 깨어날 수 있습니다. 설정에서 **GPU 온도 감시**를 끄면 줄일 수 있지만, 그러면 GPU 과열 보호도 꺼집니다.
</details>

<details>
<summary>실제 팬을 건드리지 않고 화면만 보고 싶어요</summary>

명령 프롬프트에서 `FanRpmControl.exe --demo`로 실행하세요. 가상 팬으로 동작하고, 설정도 별도 파일(`config-demo.json`)에 저장합니다.
</details>

## 빌드 및 배포

```bash
dotnet publish src/FanRpmControl -c Release -o out
```

.NET 8 SDK가 필요합니다. Visual Studio에서는 `src/FanRpmControl.sln`을 열면 됩니다.

<details>
<summary>폴더 구성</summary>

```
src/FanRpmControl/
├─ Program.cs        진입점
├─ Core/             설정, 팬 제어 로직 (피드백·안전장치·캘리브레이션)
├─ Hardware/         ASUS 드라이버, ATKACPI, GPU·배터리 온도, 진단
└─ UI/               메인 창, 트레이, 단축키·휠 입력
```

</details>

새 버전은 GitHub Actions가 빌드해서 [Releases](https://github.com/raikkonen2007/FanRpmControl/releases)에 올립니다.

- **웹에서:** [Actions → Release](https://github.com/raikkonen2007/FanRpmControl/actions/workflows/release.yml) → **Run workflow** → 버전(예: `v0.1.1`) 입력 → 실행
- **명령줄에서:**

  ```bash
  git tag v0.1.1
  git push origin v0.1.1
  ```

## 사용한 구성 요소

- [.NET 8](https://dotnet.microsoft.com/) / Windows Forms
- `AsusWinIO64.dll`: ASUS System Control Interface (팬 제어, ASUS 소유)
- [NVML](https://developer.nvidia.com/nvidia-management-library-nvml): NVIDIA GPU 온도 (NVIDIA 드라이버 포함)
- ATKACPI: ASUS ACPI 인터페이스 (진단용)
