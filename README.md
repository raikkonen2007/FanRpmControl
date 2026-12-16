# FanRpmControl

[![Build](https://github.com/raikkonen2007/FanRpmControl/actions/workflows/build.yml/badge.svg)](https://github.com/raikkonen2007/FanRpmControl/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/raikkonen2007/FanRpmControl)](https://github.com/raikkonen2007/FanRpmControl/releases/latest)

ASUS TUF Gaming FX505DU용 트레이 팬 컨트롤러입니다. 목표 RPM을 **100RPM 단위**로 정하면, 실제 RPM을 읽으면서 PWM 듀티를 자동으로 보정해 그 값을 따라가게 합니다.

## 다운로드
[Releases](https://github.com/raikkonen2007/FanRpmControl/releases/latest) 페이지에서 받으세요.

| 파일 | 설명 |
|---|---|
| `FanRpmControl-vX.Y.Z-win-x64.zip` | 설치 없이 바로 실행 (.NET 런타임 포함, 약 66MB) |
| `FanRpmControl-vX.Y.Z-win-x64-framework-dependent.zip` | [.NET 8 데스크톱 런타임](https://dotnet.microsoft.com/download/dotnet/8.0) 필요 (약 100KB) |

## 요구 사항
- Windows 10/11 64비트
- **ASUS System Control Interface** 드라이버
  - MyASUS 또는 Armoury Crate를 설치하면 함께 설치됩니다.
  - 프로그램은 `C:\Windows\System32\DriverStore\FileRepository\asussci*.inf_amd64_*\…\AsusWinIO64.dll`을 자동으로 찾습니다.
  - 못 찾으면 이 DLL을 exe와 같은 폴더에 복사해 두세요.
- 관리자 권한: 실행하면 UAC 창이 뜹니다.
- .NET은 따로 설치할 필요가 없습니다. 런타임이 exe 안에 들어 있습니다.

## 처음 실행할 때
1. `FanRpmControl.exe`를 실행하면 메인 창이 열리고, 작업 표시줄 트레이에도 숫자 아이콘이 생깁니다.
   - 왼쪽: 팬별 현재 RPM, 제어 방식(자동 / 고정 RPM), 슬라이더·숫자 입력·±100 버튼
   - 오른쪽: CPU·그래픽카드·배터리 온도, 팬 출력(듀티), 설정(과열 보호 온도, GPU 감시, 시작 시 실행, 캘리브레이션)
   - 창의 X를 누르면 트레이로 숨고 계속 실행됩니다. 트레이 아이콘을 클릭하면 다시 열립니다.
   - **하드웨어 없이 화면만 보려면** `FanRpmControl.exe --demo`로 실행하세요. 가상 팬을 쓰며 실제 팬은 건드리지 않습니다.
2. 창 오른쪽 아래(또는 트레이 메뉴)의 **캘리브레이션 실행**을 누릅니다.
   - 약 1분 동안 팬을 5%부터 100%까지 돌리며 듀티별 RPM을 측정합니다.
   - 이 측정 결과로 조절 가능한 범위가 정해지고, 목표 RPM에 빨리 수렴하게 됩니다.

## 조작
| 동작 | 기능 |
|---|---|
| 트레이 아이콘 위에서 마우스 휠 | ±100 RPM |
| `Ctrl+Alt+↑` / `Ctrl+Alt+↓` | ±100 RPM (누르고 있으면 계속 변경) |
| `Ctrl+Alt+A` | 목표 RPM 고정 ↔ 자동 모드 전환 |
| 트레이 아이콘 왼쪽 클릭 | 창 열기 |
| 창의 슬라이더 / 숫자칸 / ±100 버튼 | 목표 RPM 설정 |

목표 RPM을 바꾸면 고정 모드가 자동으로 켜집니다.

## 아이콘 읽는 법
숫자는 실제 RPM을 100으로 나눈 값입니다. 예를 들어 `32`는 약 3,200RPM이에요.
- 흰색: 목표 RPM 고정 중
- 하늘색: 자동 모드(EC 제어)
- 노란색: 방금 바꾼 목표값 (1.5초간 표시)
- 주황/빨강: 과열 보호 중
- 보라색: 캘리브레이션 중

마우스를 올리면 두 팬의 실제 RPM과 CPU·GPU·배터리 온도가 보입니다.

## 안전장치
- CPU 또는 GPU가 **90℃ 이상**이 되면 수동 제어를 풀고 EC 자동 제어로 넘깁니다. **80℃ 미만**으로 내려오면 목표 RPM으로 돌아갑니다.
- 종료, 오류, 로그오프, 절전 진입 시에는 자동 모드로 되돌립니다. 절전에서 깨어나면 다시 적용합니다.
- 작업 관리자로 강제 종료하면 되돌릴 수 없습니다. 그때는 프로그램을 한 번 다시 실행했다가 정상 종료하거나, 노트북을 재부팅하세요.

## 배터리 온도
Windows 배터리 드라이버가 온도를 제공해야 표시됩니다. 제공하지 않는 노트북에서는 "지원 안 됨"으로 나옵니다. 배터리 온도는 표시만 하고 과열 보호에는 쓰지 않습니다.

## 설정 (`%AppData%\FanRpmControl\config.json`)
과열 보호 온도와 GPU 감시는 창에서 바로 바꿀 수 있습니다.

| 항목 | 기본값 | 설명 |
|---|---|---|
| `StepRpm` | 100 | 한 번 조작할 때 바뀌는 RPM |
| `HighTempC` / `ResumeTempC` | 90 / 80 | 과열 보호 진입 / 복귀 온도 |
| `MonitorGpuTemp` | true | NVIDIA GPU 온도 감시 여부 |

`MonitorGpuTemp`를 끄면 배터리 사용 시 GPU가 깨어나는 것을 막을 수 있지만, GPU 과열 보호도 꺼집니다. `StepRpm`처럼 창에 없는 항목은 파일을 고친 뒤 프로그램을 다시 시작해야 적용됩니다.

## 빌드
```bash
dotnet publish -c Release -o out
```
.NET 8 SDK가 필요합니다. Linux에서 빌드할 때는 WindowsDesktop SDK가 포함된 Microsoft 배포판 SDK를 써야 합니다.

## 새 버전 배포
태그를 push하면 GitHub Actions가 빌드해서 Releases에 zip을 올립니다.
```bash
git tag v0.1.1
git push origin v0.1.1
```
