# Shared

클라, 방 서버(둘 다 `Client/` Unity 프로젝트), 로비 서버(`Server/`, .NET)가 함께 쓰는 계약입니다.

- 들어가는 것: 로비 서버 요청·응답 형식, 방 코드 규칙, 로비 서버 주소 형식, 프로토콜 버전
- 들어가지 않는 것: 게임 규칙(`Game.Core`는 `Client/`에 그대로), Mirror 메시지, 동작 코드

## 쓰는 곳

| 쪽 | 방법 |
|---|---|
| Unity | 로컬 패키지 `com.mrt.shared`. `Client/Packages/manifest.json`에 `"com.mrt.shared": "file:../../Shared"` |
| 로비 서버 | `Server/src/Game.Shared/Game.Shared.csproj`가 `Shared/Runtime/**/*.cs`를 링크 |

## 작성 규칙

- 두 쪽에서 모두 컴파일되도록 .NET Standard 2.1, C# 9 안에서 씁니다. nullable 주석(`string?`)은 쓰지 않습니다.
- 엔진(`UnityEngine`)과 Mirror를 참조하지 않습니다(`noEngineReferences: true`).
- 요청·응답은 `[Serializable]` 클래스의 public 필드로 만듭니다. Unity `JsonUtility`가 프로퍼티를 직렬화하지 않기 때문입니다.
- 이 폴더 안에 csproj나 빌드 산출물을 두지 않습니다. `obj/`의 `.cs`를 Unity가 컴파일합니다.
- 파일을 추가하면 Unity가 만든 `.meta`를 함께 커밋합니다.
- 형식이 바뀌어 이전 빌드와 통하지 않으면 `ProtocolVersion.Current`를 올립니다.

## 시험

```
dotnet test Server/LobbyServer.slnx
```
