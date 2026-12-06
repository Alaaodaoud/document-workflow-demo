# document-workflow-demo

A small document intake and approval service: upload a file, send it to review, approve or reject it, and get an electronic stamp that can be checked later. Built as a layered ASP.NET Core 8 Web API with EF Core, tests and CI, plus a one-page front end.

**Live demo:** not deployed (runs locally in one command, see Quick start)
**Stack:** C# 12, .NET 8, ASP.NET Core, EF Core 8 (SQLite), xUnit, OpenAPI/Swagger, GitHub Actions
**Status:** portfolio sample. All data is fictional. This is an original implementation written for this repository.

## Why this exists

Paper approvals ("print it, sign it, stamp it, file it") are still common in business processes. Moving them into software is mostly about getting the workflow rules and the evidence right, not about the upload button. This repo shows how I approach that:

- A **state machine with real rules**: the submitter cannot review their own document, only the assigned reviewer can decide, rejections need a reason, decisions are final.
- **Evidence you can re-check**: every decision gets a stamp over the document's hash, the decision, who made it and when. A verify endpoint recomputes it and re-hashes the stored file, so edits after approval are detected.
- **Safe file handling**: allow-listed types checked by content (not by the client's `Content-Type`), size limit, random storage names, safe download headers.
- **Tests that prove the rules**, including a race between two decisions and simulated tampering with the database and the file.

## Workflow

```mermaid
stateDiagram-v2
    [*] --> Received: upload
    Received --> InReview: start-review (reviewer is not the submitter)
    InReview --> Approved: approve (assigned reviewer only)
    InReview --> Rejected: reject (assigned reviewer only, reason required)
    Approved --> [*]
    Rejected --> [*]
```

Approved and Rejected are final and carry the stamp. Every transition is appended to the document's history with the actor and time.

## Architecture

```mermaid
flowchart LR
    Client["Browser UI / Swagger / HTTP client"] --> Api
    subgraph Solution
        direction TB
        Api["Api<br/>controllers, ProblemDetails mapping, OpenAPI, static UI"]
        App["Application<br/>DocumentService, DTOs, FileTypeDetector,<br/>repository and file-store interfaces"]
        Dom["Domain<br/>Document, DocumentEvent, ApprovalStamp, rules"]
        Infra["Infrastructure<br/>EF Core + migrations, LocalFileStore, seed data"]
        Api --> App --> Dom
        Infra --> App
    end
    Infra --> Db[("SQLite")]
    Infra --> Files[("File folder<br/>random key per file")]
```

Dependencies point inwards. `Domain` has no dependencies at all, so the workflow rules are unit-tested without a database or a web server. `Application` owns the interfaces (`IDocumentRepository`, `IFileStore`, `IUnitOfWork`); `Infrastructure` implements them.

## Features

- Upload a document (`.pdf`, `.png`, `.jpg`, `.jpeg`, `.txt`) with title, category and submitter
- List with filters (status, category, title search) and paging, newest first
- Status workflow `Received → InReview → Approved | Rejected`
- Assigned reviewer, four-eyes rule, mandatory rejection reason
- Electronic stamp on every decision, shown as a short code such as `6481-7EE9-A6BA-EC92`
- Audit history: every change with who, when and comment
- Verify endpoint: is the stamp still valid, and is the file still the one that was approved?
- Download the original file
- RFC 7807 error responses (`400`, `404`, `409`, `413`, `415`, `422`), health check at `/health`
- One-page UI (`wwwroot/index.html`, plain JavaScript, no build step) and Swagger UI in Development

## Screenshots

Review queue with a document waiting for a decision:

![Review queue](docs/screenshots/01-ui-review-queue.png)

An approved document with its stamp, history and a successful verification:

![Approved document with stamp](docs/screenshots/02-ui-approved-with-stamp.png)

The workflow rule "only the assigned reviewer can decide" enforced by the API and shown in the UI:

![Rule enforced](docs/screenshots/03-ui-rule-enforced.png)

OpenAPI description generated from the code and its XML comments:

![Swagger overview](docs/screenshots/04-swagger-overview.png)

## Tech stack

- C# 12 on .NET 8, ASP.NET Core controllers, Swashbuckle for OpenAPI
- EF Core 8 with SQLite, code-first migrations applied at startup
- xUnit; integration tests use `WebApplicationFactory<Program>` with a real temporary SQLite file and a real temporary file folder
- GitHub Actions: restore, build, test, and a check that the EF model matches the migrations

## Quick start

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
git clone https://github.com/Alaaodaoud/document-workflow-demo.git
cd document-workflow-demo
dotnet run --project src/DocFlow.Api
```

Open <http://localhost:5090/> for the UI or <http://localhost:5090/swagger> for the API. In Development the app creates `src/DocFlow.Api/App_Data/` (database and files), applies the migrations and loads five fictional documents in different states.

Try the whole flow from a terminal (replace the path with any PDF):

```bash
curl -s -X POST http://localhost:5090/api/documents \
  -F "File=@invoice.pdf" -F "Title=Invoice 1001" -F "Category=Invoice" -F "SubmittedBy=Alex Rivera"
# take the id from the response, then:
curl -s -X POST http://localhost:5090/api/documents/<id>/start-review -H "Content-Type: application/json" -d '{"reviewer":"Priya Nair"}'
curl -s -X POST http://localhost:5090/api/documents/<id>/approve      -H "Content-Type: application/json" -d '{"decidedBy":"Priya Nair","comment":"OK"}'
curl -s http://localhost:5090/api/documents/<id>/verify
```

## Project structure

```
src/
  DocFlow.Domain/          Document, DocumentEvent, ApprovalStamp, exceptions (no dependencies)
  DocFlow.Application/     DocumentService, DTOs, FileTypeDetector, interfaces
  DocFlow.Infrastructure/  EF Core DbContext + migrations, repositories, LocalFileStore, seed
  DocFlow.Api/             controllers, error mapping, OpenAPI, Program.cs, wwwroot/index.html
tests/
  DocFlow.UnitTests/         workflow rules, stamp, file-type detection (no I/O)
  DocFlow.IntegrationTests/  HTTP -> EF Core -> SQLite + real files
docs/screenshots/            images used in this README
```

## Decisions and trade-offs

- **Rules live in the domain, not in controllers.** `Document` is the only code that can change a status, so there is no path that skips a rule. Failed transitions leave no trace (tested).
- **The stamp is a tamper-evidence seal, not a digital signature.** It is a SHA-256 over `version | document id | file hash | decision | decided by | time`. Editing the actor, the decision, the time or the recorded file hash afterwards makes it stop matching, and a separate check re-hashes the stored file. It has no secret key, so someone with write access to the database could recompute a matching stamp. For legal-grade evidence use an HMAC with a key held outside the database, or an asymmetric signature (roadmap).
- **No authentication in v1.** Names are plain text in the request, which is enough to show the workflow and the audit trail but not to enforce who is who. The rules are written against a name so they carry over unchanged when real identities (JWT or similar) are added.
- **Check the content, not the label.** The client's `Content-Type` is ignored. The extension must be on the allow-list and the first bytes must match it, so an executable renamed to `.pdf` is refused with `415`. Stored files get a random key, and the user's file name is kept only as display text (reduced to a leaf name, control characters removed). Downloads are sent as attachments with `X-Content-Type-Options: nosniff`.
- **Uploads are buffered in memory (up to the limit, 10 MB by default).** That keeps hashing and type checks simple and avoids partial files. For large files a streaming approach with a temp file would be the next step.
- **Optimistic concurrency.** `Document.Version` is an EF Core concurrency token. If two decisions arrive at once, exactly one wins and the other gets `409` (tested).
- **File first, then database, with cleanup.** If the database write fails after the file was saved, the file is deleted so no orphan is left behind.
- **Exception filter instead of `IExceptionHandler`.** Expected business errors are mapped to problem responses inside MVC and are not logged as unhandled exceptions. Real bugs still become a `500`.
- **Dates stored as UTC ticks.** SQLite cannot sort a `DateTimeOffset` column. A value converter stores the exact UTC instant as an integer, so ordering works and nothing is lost.
- **SQLite for the sample.** It makes the repo run anywhere with no setup. **A SQL Server provider has not been tested here.**
- **Left out on purpose:** sign-in and roles, antivirus scanning, e-mail notifications, versioning of resubmitted documents, cloud storage. See the roadmap.

## Tests

```bash
dotnet test
```

76 tests: 42 unit tests for the rules and 34 integration tests that call the real HTTP pipeline.

```
Passed!  - Failed: 0, Passed: 42, Skipped: 0, Total: 42  - DocFlow.UnitTests.dll (net8.0)
Passed!  - Failed: 0, Passed: 34, Skipped: 0, Total: 34  - DocFlow.IntegrationTests.dll (net8.0)
```

What the tests cover, beyond the happy path:

| Area | Examples |
|---|---|
| Workflow rules | submitter cannot review; only the assigned reviewer decides; reject needs a reason; decisions are final; failed transitions change nothing |
| Concurrency | approve and reject at the same moment: exactly one succeeds, exactly one stamp exists |
| Upload safety | executable renamed to `.pdf` → `415`; disallowed extension → `415`; over the limit → `413` and nothing stored; client `Content-Type` ignored; path tricks in file names |
| Evidence | edited actor, edited file hash and edited stored file are each detected by `verify` |
| Querying | filters combine; search ignores case and treats `%` and `_` literally; paging is capped; newest first |
| Errors | unknown id → `404` on every read endpoint; validation → `400`; missing stored file → `404`, not `500` |

I also checked the tests can fail: removing the four-eyes rule, or dropping the actor from the stamp, each turns specific tests red.

CI also runs `dotnet ef migrations has-pending-model-changes`, so a model change cannot be merged without its migration.

## Configuration

| Setting | Purpose | Default |
|---|---|---|
| `ConnectionStrings:Default` | SQLite connection string (relative paths resolve against the API project folder) | `Data Source=App_Data/docflow.db` |
| `Storage:RootPath` | Folder for uploaded files | `App_Data/files` |
| `Storage:MaxUploadBytes` | Upload size limit | `10485760` (10 MB) |
| `Seed:SampleData` | Load fictional sample documents at startup | `true` in Development only |
| `ASPNETCORE_ENVIRONMENT` | `Development` enables Swagger | – |

No secrets are needed to run or test the project.

## Roadmap

- Sign-in (JWT) and roles: submitter, reviewer, admin
- Signed stamps (HMAC or asymmetric key held outside the database) and a printable stamped PDF
- SQL Server provider and a `docker-compose.yml`, with the integration tests run against both providers
- Streaming uploads, antivirus hook, and cloud blob storage behind `IFileStore`
- E-mail notifications and resubmission with versions

## License

MIT. See [LICENSE](LICENSE). Names, documents and sample data are fictional.
