# StoraNow

**저장 공간 정리** — 정크 · 중복 · 큰 파일 · 안 쓰는 파일 · 빈 폴더 · 프로그램 크기 · 폴더 지도 + CLI.
**Storage cleaner for Windows** — junk, duplicates, large and unused files, empty folders, program sizes, folder map, plus a CLI.

**[🌐 웹사이트 · Website](https://kgy9948.github.io/StoraNow/)** · [다운로드 · Download](../../releases/latest)

## 기능
- 정크 정리 14가지: 임시 파일(사용자 · Windows) · 휴지통 · 썸네일 캐시 · Windows 업데이트 받은 파일 · 배달 최적화 · 오류 보고서 · 오래된 Windows 기록 · 메모리/크래시 덤프 · 브라우저 캐시 · 앱 캐시 · 셰이더 캐시 · 개발 도구 캐시 · Windows.old, + DISM 구성 요소 정리
- 중복 파일: 크기 → 앞뒤 64KB → 전체 MD5 (병렬). 자동 선택, 휴지통 / 하드 링크로 합치기
- 큰 파일 · 안 쓰는 파일(마지막 수정 기준, 접근 시간 선택) · 받은 파일 폴더의 오래된 설치 파일
- 폴더 크기 (TreeSize 처럼): 펼치는 나무 · 크기 막대 · 할당 크기 · 파일 · 폴더 수 · 상위 대비 % · 마지막 변경, 보기 기준 · 단위 · 최소 크기 · 이름 찾기, 예전 스냅숏과 비교, 파일 종류 · 큰 파일 200개, CSV 내보내기
- 빈 폴더: 파일이 하나도 없는 폴더(빈 폴더만 든 것 포함)를 찾아 휴지통으로. 숨김 · 시스템 · .git 같은 프로그램 폴더는 건드리지 않음
- 프로그램 크기 · 마지막 사용(Prefetch) · 바로 제거
- FindFirstFileEx 대량 읽기 + 다중 스레드로 수십만 파일도 몇 초, 긴 경로 지원, 바로 가기 폴더(재분석 지점)는 따라가지 않음
- 심플 다크 / 심플 라이트(시스템 따름), 한국어 / English, 자체 자동 업데이트
- 설정 › 정보: 버그 리포트(개인정보를 가린 로그 ZIP + 요약이 채워진 메일) · 이메일 · X · 후원

## CLI
```
storanow drives
storanow junk [--clean] [--only temp,browser] [--all]
storanow large [DIR…] [--min 100M] [--top 50]
storanow unused [DIR…] [--days 365] [--min 10M] [--access]
storanow dupes [DIR…] [--min 1M]
storanow size <DIR> [--top 20]
storanow tree <DIR> [--depth 2] [--min 100M] [--compare] [--types] [--files 20]
storanow programs
storanow empty [DIR…] [--delete]
공통: --json  -q  -y
```

## 앱 성격
| 항목 | StoraNow |
|---|---|
| 관리자 권한 | O (필수) |
| 자동 실행 | X |
| LauncherNow 실행 버튼 | O |
| LauncherNow 관리 · 업데이트 | O · O |
| 앱 자체 자동 업데이트 | O |
| 추가 테마 · 클로드 에디션 | X · X |
| CLI | O |

## 빌드
.NET SDK 6 이상: `dotnet build -c Release` → `bin\Release\StoraNow.exe` (.NET Framework 4.8, 런타임 설치 불필요).
공용 코드 `src\Kit` 는 NowKit(NAMU.LABS 공용 UI · 업데이트 · CLI)에서 옵니다.

## English
StoraNow removes files that are safe to delete (temp files, caches, update leftovers, dumps, Windows.old), finds duplicates (recycle or merge as hard links), large and long-unused files and empty folders, shows program sizes with last use, and maps folder sizes. Fast multi-threaded scanning, long path support, Windows 10/11, ~0.3 MB.

MIT License · NAMU.LABS
