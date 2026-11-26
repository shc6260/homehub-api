# 캘린더 API PostgreSQL 통합 테스트

`WebApplicationFactory<Program>`이 루프백의 임시 포트에서 Kestrel을 실행한다. HTTP 요청은 실제 API 파이프라인과 Npgsql을 거쳐 개발 DB `homehub_db`에서 처리된다. 테스트 실행 전에 DB VM에 접근할 수 있는지, 설정한 계정이 `public.events`를 조회·등록·수정·삭제할 수 있는지 확인한다.

연결 정보는 API 프로젝트의 기존 User Secrets에 있는 `ConnectionStrings:HomeHub`를 사용한다. `ConnectionStrings__HomeHub` 환경 변수가 있으면 그 값이 우선한다. DB 이름이 `homehub_db`가 아니면 시작 시 실패한다.

VS Code 테스트 탐색기에서 바로 실행할 수 있다. 전체 테스트 실행에도 이 그룹이 포함된다. 터미널에서 통합 테스트만 실행하려면 다음 명령을 사용한다.

```sh
dotnet test HomeHub.slnx --filter 'Category=DatabaseIntegration'
```

각 테스트는 제목에 `HomeHubIntegration-<무작위 GUID>-` 표식을 붙인다. API를 통해 생성한 ID와 그 표식을 확인한 뒤 해당 일정을 수정·삭제한다. 404 수정·삭제에는 같은 테스트에서 생성하고 삭제한 ID를 사용한다. API 데이터 변경은 각각 커밋된다. 테스트 종료 시 별도 DbContext가 해당 테스트의 표식과 일치하는 행을 찾아 삭제한다.

정리 중 DB 연결이 끊기거나 프로세스가 강제 종료되면 테스트 행이 남을 수 있다. 테스트 출력의 제목 표식과 생성 ID로 잔존 행을 조회할 수 있다. 응답에서 ID를 읽지 못한 경우에는 제목 표식으로 조회한다. 정리 실패 메시지는 확인된 후보 ID를 함께 표시한다. 정리가 성공해도 삭제된 일정의 ID는 재사용되지 않을 수 있다.
