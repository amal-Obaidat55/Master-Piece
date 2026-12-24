<div align="center">

<img src="docs/images/banner.png" alt="SpeakUp AI — Walk in ready" width="100%">

# SpeakUp AI

**AI-powered interview practice, career preparation and recruitment — in Arabic and English.**

![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC-7526DC)
![SQL Server](https://img.shields.io/badge/SQL%20Server-database-2B0E43)
![Ollama](https://img.shields.io/badge/Ollama-local%20AI-222222)
![Languages](https://img.shields.io/badge/UI-العربية%20%7C%20English-EDC1EF)

[**Documentation**](docs/SpeakUp_Documentation.pdf) ·
[**Presentation**](docs/SpeakUp_Presentation.pdf) ·
[**Setup**](docs/SETUP.md) ·
[**Technical notes**](docs/TECHNICAL-NOTES.md)

</div>

<div dir="rtl">

> **SpeakUp AI** منصة تساعد الطلاب والباحثين عن عمل على التحضير للمقابلات: تحليل السيرة الذاتية، ومقابلة تجريبية بالعربية أو الإنجليزية (وتفهم العامية)، وتقييم وخطة تدريب، ثم التواصل مع الخبراء والتقديم على الوظائف.

</div>

---

## Contents

[The problem](#the-problem) · [How it works](#how-it-works) · [Features](#features) · [Screenshots](#screenshots) · [Tech stack](#tech-stack) · [Quick start](#quick-start) · [Tests](#tests) · [Project files](#project-files) · [Limitations](#limitations-and-next-steps)

## The problem

| Who | What is hard today |
|---|---|
| **Job seekers** | Limited interview practice and unclear CV gaps |
| **Employers** | Screening candidates takes time |
| **Career experts** | Scattered bookings and little context about progress |

## How it works

![The five steps from uploading a CV to connecting with experts and jobs. A completed CV analysis and a score of 50% or more unlock the last step; below that, follow the training plan and practise again.](docs/images/journey.png)

## Features

<table>
<tr>
<td width="50%" valign="top">

### 👤 Job seeker
- CV analysis against a job description, with evidence for each requirement
- Optimized CV export to Word
- Adaptive mock interviews, typed or spoken
- Arabic interviewer voice, everyday Arabic accepted
- Feedback reports, STAR and communication review
- Training lessons, quizzes and an interview coach
- Job search, applications and expert booking

</td>
<td width="50%" valign="top">

### 🏢 Employer
- Company profile and job publishing
- AI-assisted candidate matching and comparison
- Recruitment pipeline and interview calendar
- Scorecards, messages and hiring insights

### 🎓 Expert
- Profile, weekly availability and published sessions
- Booking management, notes and reviews

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### 🛡️ Admin
Users and access, question bank, scoring rubric, content, schedules, platform settings, append-only audit log and sandbox payment ledger.

</td>
</tr>
</table>

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/images/home.jpg" alt="Home page"><br><sub><b>Home</b></sub></td>
<td width="50%"><img src="docs/images/dashboard.jpg" alt="Job seeker dashboard"><br><sub><b>Job seeker dashboard</b></sub></td>
</tr>
<tr>
<td><img src="docs/images/cv-analyzer.jpg" alt="CV analyzer"><br><sub><b>CV analyzer</b></sub></td>
<td><img src="docs/images/interview-setup.jpg" alt="Interview setup"><br><sub><b>Interview setup</b></sub></td>
</tr>
<tr>
<td><img src="docs/images/report.jpg" alt="Interview report"><br><sub><b>Interview report</b></sub></td>
<td><img src="docs/images/training-history.jpg" alt="Training history"><br><sub><b>Training history</b></sub></td>
</tr>
<tr>
<td><img src="docs/images/employer.jpg" alt="Employer dashboard"><br><sub><b>Employer</b></sub></td>
<td><img src="docs/images/expert.jpg" alt="Expert dashboard"><br><sub><b>Expert</b></sub></td>
</tr>
<tr>
<td><img src="docs/images/admin.jpg" alt="Admin overview"><br><sub><b>Admin</b></sub></td>
<td><img src="docs/images/plans.jpg" alt="Subscription plans"><br><sub><b>Plans (test mode)</b></sub></td>
</tr>
</table>

## Tech stack

| Layer | Technology |
|---|---|
| Web | C#, ASP.NET Core MVC (.NET 10), Razor, HTML, CSS, JavaScript |
| Data | SQL Server, `Microsoft.Data.SqlClient` with parameterized SQL |
| AI | Ollama (Qwen models); OpenAI optional |
| Speech | Edge-TTS for the interviewer voice, whisper.cpp for transcription |
| Documents and email | PdfPig, Word export, MailKit |
| Payments | JoPACC sandbox, development only |

![System architecture](docs/images/architecture.png)

## Quick start

You need the **.NET 10 SDK**, **SQL Server** and a modern browser. Prepare the database with the SQL scripts listed in the [setup guide](docs/SETUP.md), then run:

```powershell
dotnet run --project SpeakUp.csproj --urls http://localhost:5050
```

Open <http://localhost:5050> and sign up as a job seeker, employer or expert.

**Optional, for the AI and voice features:**

```powershell
ollama pull qwen3.5:9b-q4_K_M
```

```powershell
ollama pull qwen3.5:4b
```

```powershell
python -m venv .venv; .\.venv\Scripts\python.exe -m pip install -r requirements.txt
```

Speech transcription, SMTP, search and the other options are covered in the [setup guide](docs/SETUP.md).

## Tests

Each folder under `tests/` is a console program:

```powershell
dotnet run --project tests/LearningQuality
```

Some need a local SQL Server. `PasswordResetFlow` and `NotificationDelivery` use the configured development database rather than a disposable one. Stop the running app first, or the build cannot replace its files.

## Project files

```text
Controllers/   request handling per role
Models/        data access and business rules
Ai/            CV analysis, interviews, coaching and speech
Views/         Razor screens
wwwroot/       CSS, JavaScript and media
Sql/           database setup scripts
tests/         checks
docs/          documentation, presentation, setup and notes
deploy/        container deployment files
```

| File | Description |
|---|---|
| [Documentation (PDF)](docs/SpeakUp_Documentation.pdf) · [Word](docs/SpeakUp_Documentation.docx) | Full project report |
| [Presentation (PDF)](docs/SpeakUp_Presentation.pdf) · [PowerPoint](docs/SpeakUp_Presentation.pptx) | Graduation presentation |
| [Setup guide](docs/SETUP.md) | Database, AI, speech, email and configuration |
| [Technical notes](docs/TECHNICAL-NOTES.md) | Training, quizzes, speech and workspace behaviour |

## Limitations and next steps

- This is a development demonstration with no public deployment yet.
- Payments are test only, and usage limits are not enforced.
- Speech transcription can mishear words.
- Next: production hosting and security review, accessibility and device testing, user feedback study.

---

<div align="center">

**Amal Obaidat** · Graduation project · Orange Coding Academy, Irbid

*Turn interview anxiety into confidence.*

</div>
