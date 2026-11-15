# HomeHub — Codex 개발 지침

## 프로젝트 개요
HomeHub는 가족이 함께 사용하는 생활 관리 서비스다.

1차 목표는 공용 캘린더의 일반 일정 CRUD 구현이다. 이후 반복 일정, 교대근무, 알림, 레시피, 가계부 기능을 단계적으로 확장한다.

## 기술 스택
- Language: C#
- Backend: ASP.NET Core (.NET 10)
- ORM: Entity Framework Core
- Database Provider: Npgsql
- Database: PostgreSQL 18
- Deployment: Ubuntu Server, Docker Compose
- Development: macOS, VS Code
- Clients: Web, WPF, Tablet

## 개발 원칙
- 기존 코드와 프로젝트 구조를 먼저 분석한다.
- 실제 요구사항에 맞춰 단순하고 유지보수하기 쉬운 구조를 우선한다.
- 초기부터 불필요한 추상화나 MSA 구조를 도입하지 않는다.
- 설계 예정과 구현 완료 상태를 구분한다.
- 기존 사용자 변경사항을 요청 없이 되돌리지 않는다.
- 불확실한 요구사항은 임의로 확정하지 않는다.

## 코드 변경 및 검증
- 변경 전 영향 범위를 확인한다.
- 코드 변경 후 가능한 범위에서 빌드와 테스트를 실행한다.
- 테스트하지 못한 항목은 명시한다.
- 변경 내용과 주요 설계 이유를 간결하게 보고한다.

## 데이터베이스
- EF Core와 Npgsql을 사용한다.
- 기존 PostgreSQL 스키마를 확인한 후 변경한다.
- 운영 데이터 삭제나 파괴적인 Migration은 승인 없이 실행하지 않는다.
- 비밀번호와 연결 문자열의 민감정보를 Git에 저장하지 않는다.

## 배포
- Application VM에서 Docker Compose로 API를 실행한다.
- 향후 Jenkins 기반 CI/CD를 도입한다.
- Jenkins 파이프라인은 수동 실행을 기본으로 한다.
- Git Push 시 자동 배포하지 않는다.
- AI 코드 검증 단계는 도입 검토 중이며 아직 확정되지 않았다.

## 작업 방식
- 구현 전에 필요한 설계를 검토한다.
- 요청 범위를 벗어나는 리팩터링은 하지 않는다.
- 코드 수정 시 변경 파일, 검증 결과, 남은 위험을 보고한다.
- 설계 결정은 필요한 경우 프로젝트 문서에 기록한다.