# 근무표 분석과 일정 반영 API

| API | 요청 및 응답 |
| --- | --- |
| `POST /api/ai/schedule-extraction` | `multipart/form-data`의 `image` 필드로 PNG·JPEG·정적 WebP(최대 10 MiB)를 받는다. 응답은 `status`, `errorCode`, `errorMessage`, `warnings`, `schedules`다. |
| `GET /api/import-sources` | 반영 대상 목록 `[{ "id": 7, "name": "내 근무표" }]`을 반환한다. |
| `POST /api/schedule-imports/preview` | 확정한 일정을 비교하고 `importSourceId`, `willCreateImportSource`, 날짜별 `rows`, `counts`, `previewToken`을 반환한다. |
| `POST /api/schedule-imports/apply` | 같은 요청 본문에 `previewToken`을 추가해 보낸다. `importSource`, `createdImportSource`, `counts`를 반환한다. |

## 이미지 분석

OpenAI Responses API를 사용한다. 모델은 `OpenAI:Model`(기본값 `gpt-5.4-mini`), 키는 개발 User Secrets의 `OpenAI:ApiKey` 또는 환경변수 `OpenAI__ApiKey`에서 읽는다. 별도 프롬프트와 DTO 기반 strict JSON Schema로 계획(P) 근무를 추출한다. 이미지와 분석 결과는 HomeHub DB에 저장하지 않는다.

각 일정은 `month`, `day`, `dayOfWeek`, `startTime`, `endTime`, `attendanceCode`, `workStatus`를 반환한다. 시간 형식은 `HH:mm`이며 `OFF`의 시간은 둘 다 `null`이다. 사용자 확정 날짜에는 연도를 포함한다. 분석 결과 `SUCCESS`, `PARTIAL`, `FAILED`는 HTTP 200으로, OpenAI 호출·응답 오류는 502, 설정 오류는 503, 타임아웃은 504로 반환한다.

## 미리보기와 최종 반영

```json
{
  "eventTypeId": 2,
  "importSourceName": "내 근무표",
  "schedules": [
    {"date":"2026-12-15","title":"야간 근무","startTime":"22:00","endTime":"06:00","workStatus":"WORK","isExcluded":false}
  ]
}
```

- 반영 대상 이름은 앞뒤를 잘라 1~100자로 검증한다. 같은 이름은 기존 ID를 사용하며 새 대상은 최종 반영에서 생성한다.
- 같은 반영 대상과 시작일로 비교한다. 날짜별 상태는 `INSERT`, `UPDATE`, `DELETE`, `UNCHANGED`, `NONE`, `SKIP`, `CONFLICT`다. 유형이 바뀌면 기존 ID를 유지해 수정하고, 종료 시간이 시작 시간보다 이르면 다음 날 종료로 계산한다.
- 확정 휴무는 기존 일정을 삭제한다. 불확실·제외 일정, 다른 반영 대상, 직접 등록 일정, 요청에 없는 날짜는 보존한다.
- 미리보기는 조회만 수행한다. 한 날짜에 기존 일정이 여러 건이면 `CONFLICT`로 표시하고 토큰을 발급하지 않는다. 요청이나 관련 일정이 달라졌거나 토큰이 만료되면 최종 반영은 `409 PREVIEW_REQUIRED`를 반환한다. 토큰 유효기간은 30분이며 다중 인스턴스에서는 Data Protection 키를 공유한다.
- 최종 반영은 `events` 쓰기 잠금 아래 다시 비교하고, 신규 대상 생성과 일정 변경을 한 트랜잭션에 커밋한다. 대상 이름 중복은 기존 `UNIQUE` 제약으로 방지한다.
