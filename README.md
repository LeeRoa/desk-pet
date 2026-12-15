# LeeRoa's DeskPet

화면 속을 돌아다니는 윈도우 데스크톱 펫입니다. C# WinForms 단일 파일(`Program.cs`)이며
윈도우에 기본 포함된 `csc.exe` 로 컴파일합니다. (별도 설치 불필요)

## 기능
- 모니터 여러 개, 다른 창 위/옆/아래 테두리 타기, 점프와 낙하
- 밥 주기 / 놀아주기 / 재우기 / 괴롭히기, 정각 알림, 혼잣말과 알쓸신잡 말풍선
- AI 대화 (Gemini 무료 / Ollama 로컬 / Anthropic) — 우클릭 → "AI 키 설정"
- `sprites` 폴더의 PNG 로 모습 교체 (없으면 코드로 그린 기본 캐릭터)

## 빌드
```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /codepage:65001 /target:winexe ^
  /out:DeskPet.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Program.cs
```

## 스프라이트
`sprites\<동작>\1.png ...` (idle, walk, walk_*, play, play_*, eat, sleep, sad, drag, fall, hang).
`sprites\config.txt` 에서 크기, fps, 말풍선 문구(`say.동작=문구1|문구2`)를 설정합니다.
이 저장소의 sprites 폴더에는 원작 캐릭터 이미지가 들어 있습니다. 개인 팬 프로젝트용이며 상업적 이용·재배포는 하지 마세요. 권리자가 요청하면 삭제합니다.

## 설정 위치
`%USERPROFILE%\.desk-pet\` (상태 `pet.txt`, 설정 `settings.txt`, `chat.txt`, `persona.txt`, API 키 파일)
API 키는 저장소나 exe 에 포함되지 않습니다.
