# 🎤 SpeakUp AI

### Practice with Confidence. Interview with Success.

SpeakUp AI is an AI-powered interview preparation platform designed to help job seekers improve their interview skills, prepare for job opportunities, and build confidence through personalized practice and feedback.

The platform also provides tools for employers to manage job opportunities and candidates.

---

## 📌 About the Project

Job interviews can be stressful, especially for people who lack experience or confidence. SpeakUp AI aims to make interview preparation easier, smarter, and more accessible.

Users can analyze their CVs, prepare for specific job descriptions, practice interview questions, and receive feedback to identify their strengths and areas for improvement.

## 🎯 Project Objectives

- Help job seekers prepare for real job interviews.
- Improve communication skills and interview confidence.
- Analyze CVs and suggest improvements.
- Generate interview questions based on job descriptions.
- Provide personalized feedback and performance reports.
- Track users' progress over time.
- Help employers manage job opportunities and candidates.

## ✨ Features

### 👤 Job Seeker

- **CV Analyzer:** Analyze CVs and suggest improvements.
- **Job Description Analysis:** Identify the skills and requirements needed for a specific job.
- **AI Interview Practice:** Practice job-related interview questions.
- **Interview Room:** Experience simulated job interviews.
- **Performance Reports:** Review answers, strengths, and weaknesses.
- **STAR Method Analyzer:** Improve behavioral interview answers using the STAR method.
- **Progress Tracking:** Monitor interview practice and skill development.
- **Personal Dashboard:** Manage interview sessions, results, and progress.

### 🏢 Employer

- **Employer Dashboard:** Manage job-related activities.
- **Job Management:** Create, edit, and manage job postings.
- **Candidate Management:** Review and organize job applications.
- **Candidate Profiles:** View candidate information.
- **Application Tracking:** Track application statuses.

### 🛡️ Admin

- **Admin Dashboard:** Monitor platform activities.
- **User Management:** Manage job seeker and employer accounts.
- **Job Management:** Review and manage job postings.
- **Platform Monitoring:** Oversee platform operations.

## 🛠️ Technologies Used

- **HTML5** — Structure of web pages.
- **CSS3** — Styling, responsive design, animations, and themes.
- **JavaScript** — Frontend interactions and dynamic functionality.
- **C#** — Backend programming.
- **ASP.NET** — Web application development.
- **SQL Server** — Database management.

## 🎨 UI/UX Design

SpeakUp AI provides a modern and user-friendly interface with:

- Modern purple-themed visual identity.
- Responsive design for different screen sizes.
- Dark mode support.
- Smooth animations and interactive elements.
- Clear navigation and organized dashboards.
- User-friendly layouts for different account roles.

## 🚀 Getting Started

### Prerequisites

- .NET 10 SDK
- SQL Server (the default local Windows instance is configured in `appsettings.json`)
- A modern web browser.

### Installation

1. In SQL Server Management Studio, connect to `localhost`. Run `SQLQuery1.sql` only if the `SpeakUpAI` database does not exist. Run `Sql/MvcSetup.sql`, `Sql/AdminSetup.sql`, `Sql/ExpertSetup.sql`, `Sql/EmployerSetup.sql`, `Sql/JobSeekerSetup.sql`, and `Sql/ApplicationJourneySetup.sql` in that order to prepare the existing database. Run `Sql/ApplicationJourneySetup.sql` when upgrading an already prepared database to enable application details and follow-ups.
2. For a named SQL Server instance or a different database, put your connection string in `ConnectionStrings:SpeakUp` in `appsettings.Local.json`, or set the `ConnectionStrings__SpeakUp` environment variable.
3. From the repository folder, start the MVC project.

   ```powershell
   dotnet run --project SpeakUp.csproj --urls http://localhost:5050
   ```

4. Open [SpeakUp](http://localhost:5050). In the sign-up form, choose Job seeker, Employer, or Expert to open the corresponding workspace.

The site uses MVC routes in the form `/{controller}/{action}`. Both `/` and `/Home/Index` open the home page. Sign in at `/Account/Login`. The workspace dashboards are `/JobSeeker/Dashboard`, `/Employer/Dashboard`, `/Expert/Dashboard` and `/Admin/Dashboard`. Known legacy page links redirect to the corresponding actions and keep their query parameters.

Run `Sql/PublishedSessionsSetup.sql` after `Sql/ExpertSetup.sql` when installing or upgrading the expert workspace. Experts can publish individual appointments with a title, description, date, duration and price at `/Expert/ManageSessions`. Published appointments appear in the existing booking calendar. Each appointment accepts one candidate. Booked appointments retain their details and cannot be edited or deleted.

Company interview research searches public company-and-role interview reports, including indexed LinkedIn posts. It fetches report pages and checks quoted evidence before labeling questions as reported. Multiple distinct report pages are required for the multiple-sources label. Search snippets and job ads cannot establish that an employer asked a question. If reports are unavailable, results are explicitly labeled as suggested practice.

For Google result retrieval through [Serper](https://serper.dev/), set `Search:SerperApiKey` in local configuration or the `SERPER_API_KEY` environment variable. The key stays server-side. Only the company, job title and interview search terms are sent to the search provider. Public Google HTML and Bing RSS are attempted when the API is unavailable, and may be blocked or return insufficient results. Direct Google and LinkedIn searches remain available in the brief. Existing saved research is refreshed when the user runs company research again.

The sample SQL accounts have placeholder password hashes. To enable a sample account, set its password locally. The command prompts for the password.

```powershell
dotnet run --project SpeakUp.csproj -- --set-password admin@speakup.example.com
```

Sample employer and expert accounts are `sara.hr@example.com` and `maya.expert@example.com`. The sign-in form routes each account to its own workspace.

### Local CV analysis with Ollama

Run the current `Sql/JobSeekerSetup.sql` on existing databases before starting the updated application. The upgrade also lets saved CV reports stay in CV history after their original files are deleted.

Start Ollama on the same machine as SpeakUp to enable optional CV wording edits. SpeakUp connects to Ollama on port 11434 with no API key or per-request charges. The evidence check and Word export also run locally when the model is unavailable.

```powershell
ollama pull qwen3.5:9b-q4_K_M
dotnet run --project SpeakUp.csproj --urls http://localhost:5050
```

From **CV analyzer**, upload a CV and paste a job posting. The report shows the scoring calculation and the original excerpts for each evaluated requirement. Open **Optimized CV**, review the applied wording edits, and use **Download Word (.docx)** to export the editable draft. The report identifies Ollama when a model edit was accepted. When the configured model is missing, SpeakUp can use the installed `qwen3.5:4b` fallback. To always use the smaller model, set `Ollama__Model=qwen3.5:4b`.

### Local interview setup

The interview uses Ollama `qwen3.5:4b` by default for opening questions, follow-ups and coaching reports. Set `Ollama__InterviewModel` to another installed local model if needed. The CV review can be started without a job posting. Add a posting for a job-specific fit score.

Interview Coach can suggest additional Arabic or English videos from a selection of career resources and link to a topic search on YouTube. To include live video results in the chat, enable YouTube Data API v3 in Google Cloud and set `YouTube:ApiKey` in .NET user secrets or `YouTube__ApiKey` in the server environment. The service sends only a predefined topic and language to YouTube. It filters the returned videos against the account's training plan and recent recommendations before displaying them.

Run the current `Sql/JobSeekerSetup.sql` on an existing database before deploying the communication report. The upgrade adds nullable fields for delivery measurements and communication feedback. Use the language button in the site navigation to switch the platform between English and Arabic. The language selected in interview setup is used for the session's questions, coaching feedback and language exercises.

For spoken interview questions, install [Edge-TTS](https://github.com/rany2/edge-tts) with Python 3.9 or newer on the SpeakUp server. Edge-TTS sends the question text to Microsoft's online speech service. The room reads questions aloud when the option is enabled, and **Hear it again** plays the current question on demand.

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
```

SpeakUp uses `.venv` in its content root when available. If Python is installed elsewhere, set `EdgeTts__Python` to its executable. English defaults to `en-US-JennyNeural` and Arabic to `ar-JO-SanaNeural`. Set `EdgeTts__Voices__ar` or `EdgeTts__Voices__en` to change either voice. For a custom interview language, set the voice under its language code.

When reading is enabled, the room prepares audio for the first question in the lobby and prepares each follow-up while loading the next question. Arabic questions use the selected Arabic voice in one continuous pass, including English project or tool names. If that voice fails, the whole question is retried with the multilingual fallback configured by `EdgeTts__ArabicMixedVoice`. A failed voice attempt is limited to 12 seconds so the fallback can run within the overall deadline. English questions use the English locale selected for the interview. Questions stay hidden until their audio is decoded and ready.

For automatic voice transcription, place the `whisper.cpp` CLI in `.venv/whisper/Release` and a multilingual model in `.venv/whisper`. SpeakUp prefers `ggml-small-q5_1.bin` for previews and can use `ggml-base-q5_1.bin`. With local CLI transcription, install [Whisper Large-v3 Turbo Q5](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-large-v3-turbo-q5_0.bin) in `.venv/whisper` to use it automatically for final Arabic transcripts. Use `Whisper__ArabicModel` for a separate Arabic model path or `Whisper__Model` to override the general model. A local [whisper.cpp server](https://github.com/ggml-org/whisper.cpp/blob/master/examples/server/README.md) can also handle transcription with the model it has loaded. Use a loopback address and leave file conversion disabled. The room displays a preliminary transcript during recording and updates it after the candidate stops. The candidate can correct the transcript before sending the answer for analysis.

```powershell
whisper-server --host 127.0.0.1 --port 8091 -m /path/to/ggml-base-q5_1.bin -l auto --no-gpu
$env:Whisper__Endpoint = 'http://127.0.0.1:8091/inference'
dotnet run --project SpeakUp.csproj --urls http://localhost:5050
```

If transcription is unavailable, candidates can use typed answers or supply a transcript alongside a recording. Serve the deployed interview room over HTTPS for microphone access.

The browser estimates speaking time, pauses and pitch variation for recorded answers. Follow-ups use the answer and the available delivery cues. The communication report shows separate language and speaking feedback, including an estimated speaking pace when a transcript is available. The training plan adds language and speaking exercises with videos for the selected interview language.

### Optional OpenAI interview setup

Company research in the CV analyzer uses locally installed Ollama (`Ollama:Model`) and public company/posting pages plus Bing RSS snippets; CV text is never included in web searches. Search snippets are filtered against the company and role. LinkedIn job descriptions are used only when the exact page exposes matching employer and role metadata; a public matching post summary can inform the brief but is not imported as a job description. Private or unverifiable posts require pasting the description. Interview setup uses OpenAI web search when configured and falls back to this local research path if the request fails. Keep the site URL and LinkedIn job link accurate so the sources can be checked.

Run the updated `Sql/JobSeekerSetup.sql` on existing databases before deploying; it adds the interview context field and updates the preparation journey. A completed interview score of at least 50% unlocks expert booking and job applications after CV analysis. Below 50%, candidates complete their training and take a follow-up interview. Apply `Sql/PreparationThreshold50.sql` to update the access rule on an existing database. The CV analysis result links to a prefilled interview setup with its CV, job description, company, website, and LinkedIn URL. Research failure does not prevent practice with a pasted description. Restart the application after rebuilding.

For AI interview practice features in a Development run, set the API key from the project directory using .NET User Secrets.

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "<your OpenAI API key>"
dotnet run --project SpeakUp.csproj --urls http://localhost:5050
```

For deployment, provide `OPENAI_API_KEY` through the hosting environment's secret settings. Model IDs can be configured with `OpenAI__TextModel` and `OpenAI__TranscriptionModel`. The defaults are `gpt-6.2-sol` and `gpt-transcribe`. The server calls the Responses and Audio Transcriptions endpoints. API access and billing must be enabled for the project that owns the key.

Use a sample CV and an example job description to verify the integration. Open **Practice for this job**, enter the real interview date and start a mock interview. A follow-up should build on the previous answer. The report should show audio playback, the transcript, evidence from the answer, STAR excerpts, and coaching scores. The Training Plan should show exercises and videos scheduled before the interview date.

Interview generation and review use the selected job context, optional CV text, and interview answers. The UI discloses OpenAI processing for these actions. The server removes email addresses and obvious phone numbers from text inputs. Recorded audio is sent for transcription. Use synthetic data for demonstrations and serve the deployed interview room over HTTPS for microphone access.

### Admin workspace

Sign in as an admin and open `/Admin/Dashboard`. The existing admin screens read and update the SQL records for users, interviews, question bank and preview, interview options, scoring, schedules, the CV review queue, site content, access controls and platform settings.

The dashboard has interview filters, status and type charts, a paged details table, CSV export, and Quick Actions with summaries across the admin workspace.

Run the current `Sql/MvcSetup.sql` on existing databases to add email confirmation, password reset, and notification email queue fields. In **Admin → Platform settings → Email delivery**, enter your SMTP provider's STARTTLS hostname and port, sender address, credentials if required, and the site URL that recipients can open. Enable delivery and use **Send a test email to me** to verify it. New self-service signups require a six-digit email confirmation code that expires after 24 hours. Signing in with the correct password on a pending account resends the code at most once per minute. Password reset links expire after one hour. New in-app notifications are also queued for email delivery. Persist the ASP.NET Data Protection key ring across restarts and replicas so the saved SMTP password and outstanding links remain usable.

Question previews use the saved question bank. Standard report regeneration uses saved answers and, when published and applicable, the scoring criteria. Notifications remain inside SpeakUp and are also queued for email when SMTP delivery is enabled. Apply `Sql/NotificationEmailDelivery.sql` for accepted timestamps and explicit failed states after exhausted retries. The operational `tests/NotificationDelivery` utility sends nothing unless invoked with `--send-notification <notification-id> <owner-id>` to resend exactly one notification.

Password reset links open a standalone page, expire after one hour, and are checked against the pending database request on both GET and POST. After saving a hashed new password, the link becomes unusable and login accepts the new password. Deployment files are in `Dockerfile` and `deploy/compose.yaml`; follow `deploy/PASSWORD-RESET.txt`. The reset host must share the application's SQL database and persistent Data Protection keys. `appsettings.Local.json` is excluded from publish output. No public hosting account is included by the repository.

### Project structure

- `Controllers` handles page requests and ordinary HTML form submissions.
- `Models` contains the data models and parameterized SQL queries.
- `Views` contains the original screens as Razor views.
- `wwwroot` contains the CSS, JavaScript, and video.

Account registration, sign-in, all three role workspaces, and the admin workspace use SQL Server.

### Job seeker workspace

The mock interview uses an analyzed CV, role, level and job description. SpeakUp saves each answer with the next question as the interview progresses. Completed reports link to their own dated exercises and vetted videos. The current plan is the latest completed mock interview tied to an analyzed CV and at least one answer. Mark every task complete to unlock expert booking and applications. Job recommendations use documented CV evidence and, for a related role with a scored practice report, blend 85% CV fit with 15% practice performance. The percentage is a preparation estimate.

The CV analyzer reads text-based PDF, DOCX, and UTF-8 TXT files. The evidence check distinguishes demonstrated, partial, listed, and missing evidence from the extracted CV and applies a fixed scoring formula. Must-have qualifications carry a weight of 3, responsibilities a weight of 2, and preferred qualifications a weight of 1. Document checks report text extraction, recognizable headings, and detectable DOCX layout features. Optimize CV applies wording edits verified against the original text and exports the entire editable draft as a new Word file. A compatible Word original retains its formatting. PDF, TXT, and complex Word edits export with a clean Word layout. Historical results retain their original scores and can be analyzed again with the current rubric.

### Expert workspace

Use the expert account to edit its public profile, set weekly hours, and block dates. A signed-in job seeker can request an available time from Find Experts. The expert can accept or decline the request, save an HTTPS meeting link, and add notes for a completed session. My Sessions reflects those changes. Reviews come from the saved review records and earnings show the recorded values of completed sessions.

### Employer workspace

Save a company profile, publish a job, and follow applications in Applicants and Recruitment Pipeline. Hiring Insights reports application stages and job views; Interview Calendar shows upcoming interviews. Candidate profiles include a per-user scorecard and an evidence-based AI brief. Candidate Messages delivers reviewed messages through SpeakUp notifications. AI can suggest clearer job copy, draft candidate messages, and generate role-focused interview questions; the local Ollama model must be running. AI suggestions are advisory and do not make hiring decisions. Invite an existing employer account through Settings to share access to the company hiring workspace.

Run the current `Sql/EmployerSetup.sql` on an existing database to create the employer scorecard and message tables before using these additions. The setup script is safe to rerun.

## 📂 Main Sections

- Landing Page
- Login and Sign Up
- Job Seeker Dashboard
- CV Analyzer
- Job Description Analysis
- Interview Room
- Interview Results
- Detailed Feedback Report
- STAR Method Analyzer
- Progress Tracking
- Employer Dashboard
- Job Management
- Candidate Management
- Admin Dashboard

## 🔮 Future Improvements

- Develop live conversational audio for interview simulations.
- Extend SQL-backed workflows to the remaining demo features.
- Add multilingual support.
- Improve accessibility and user experience.

## 🎓 Project Purpose

SpeakUp AI is a web development project that combines modern web technologies and AI-assisted career preparation to help users become more confident and better prepared for job interviews.

## 👩‍💻 Contributors

**Project Name:** SpeakUp AI

**Project Type:** Web Application
**Author:**Amal Obaidat

---

### 💜 SpeakUp AI

*Turn interview anxiety into confidence.*


Learning resources and quizzes use the exact supported skill rather than a generic video category. Coding lessons are selected from the verified W3Schools catalogue in `LearningResources` and fetched before use. When W3Schools does not cover a skill, the application uses relevant official documentation. Unmapped technical gaps use the research topic: the local AI identifies a technical concept, searches approved publishers and their linked chapter indexes, downloads candidate lessons and checks relevance before use. Search snippets and guessed URLs cannot serve as lesson evidence. Interview skills are taught and practised inside SpeakUp, with external careers resources kept as optional references. Arabic UI labels do not imply that an English source is Arabic. The coach provides interview sample answers without inventing personal experience and can recommend official documentation. YouTube recommendations require live public-video metadata matching the requested topic and audio language; without a match the UI offers a labelled search link, not an unverified video ID.

Training exercises generated from reviews require an answer number, a verified quote, a measured gap in an applicable score, and an observable success criterion. Language and delivery exercises are added only when evidence supports them. The preparation quiz fetches the task’s lessons, generates 3–6 questions (up to 12 for a broad combined task), verifies supporting quotes against that lesson, and runs a separate correctness/relevance review. Failure to fetch or validate the source leaves the task incomplete and offers retry. Answers and explanations stay on the server until grading; a random attempt is bound to the signed-in candidate and task, expires after 30 minutes, and cannot be submitted twice.

Quiz preparation uses `Ollama__QuizModel` when set, otherwise the configured interview model, then the evaluation model. It sends relevant source excerpts instead of duplicating the complete lesson in both model calls. Opening a training source begins preparation while the candidate reads. Requests for the same candidate/task/language share preparation; a validated unsubmitted quiz is reused for 20 minutes, and grading consumes the attempt so a retry generates a new quiz. AI request cancellation returns no result rather than rethrowing it as an application failure.

Training tasks sharing a lesson URL within the same interview plan and language are combined into one activity. All original evidence and objectives are retained; lesson links are unique across the plan. A reviewed quiz is bound to every member and a hash of the objectives. Passing updates all assessed members in one transaction; history and journey progress use grouped totals. W3Schools extraction reads the lesson area and preserves headings/SQL dialect context, excluding site menus and promotions. `tests/LearningQuality --plan` verifies the existing plan without changing progress; `--plan --check-progress` additionally verifies grouped updates in an explicitly rolled-back SQL transaction.

AI training activities explain an evidenced weakness using the original goals, role, saved seniority/difficulty, job description and CV context. The tutor supplies steps, a clearly hypothetical worked example and a different realistic interview scenario. Each submitted answer is assessed independently against every goal using exact answer quotations, then the grading itself is reviewed. Historical failed answers are not copied into the current grading input. Missing personal facts use explicit fill-in placeholders, and invalid feedback is revised before display. Interview training requires two consecutive reviewed successful responses; technical training retains its source-grounded quiz. Sessions are bound to the candidate and objective fingerprint and kept in memory for 90 minutes; completed task status persists in SQL.

The training activity supports optional microphone recording (permission requested only on click). Audio is converted to mono 16-kHz PCM WAV, transcribed server-side in the interview language, and used to measure pace and pauses. Delivery tasks cannot complete from text alone; both skill criteria and recorded practice targets must pass. These measurements do not diagnose confidence, pronunciation or body language.

Recorded-answer review streams transcription, assessment and independent verification stages beside the answer, with bounded waiting and a retryable error that preserves the recording and recognised transcript. Short real spoken answers (including “I don't know” and “لا أعلم”) receive feedback instead of being treated as transcription failures. Quiz prefetch starts after successful technical practice to avoid competing with voice review. `--stream` covers the production audio review response with synthetic ASR/model fixtures, including short English/Arabic answers and rejected grading. `--voice-review <wav-path>` exercises installed transcription and the actual local grader using a synthetic English recording of an unknown answer; it never updates candidate progress.

Quiz grading highlights the selected wrong choice in red and the correct choice in green, with text labels/icons for accessibility. Explanation and collapsible evidence appear beneath each question only after submission. The prepare endpoint never returns correct-choice indices.

Interview question planning and adaptive follow-ups distinguish tool names from actual projects. Bare TypeScript skills receive level-appropriate type-safety/code questions; project-scale questions require an identified system. Pending unanswered incoherent questions are repaired when an active room is loaded, while recorded or answered questions are preserved.

Validation: `tests/LearningQuality --tutor` exercises live Arabic coaching with a vague answer and a specific improved answer. `--research` checks runtime discovery outside the catalogue and official .NET lessons. Standard checks cover task/owner binding, repeated rounds, unsupported quotes, combined-goal coverage, W3Schools fallback and audio pace/silence detection.

Lesson preparation streams actual phases as NDJSON when requested by the training dialog: analysis, reference loading, writing, independent review, revision and readiness. The progress bar advances only on these events; elapsed time and approximate remaining time stay visible while preparing. Rejected drafts receive a bounded revision budget and are never shown as completed lessons. SQL reference excerpts preserve vendor sections across subheadings. Language/delivery coaching remains distinct from coding assessments even when it mentions technical terms; technical documents can still support accurate terminology. `--tutor-plan` diagnoses the current saved plan without updating candidate progress.

Reference selection retains complete small lessons and SQL vendor sections, including short code declarations and table rows. Large references reserve relevant paragraphs before adding nearby context, with a shared context budget across sources. This prevents generic goal words from displacing a relevant definition. `--source-digest` checks the actual W3Schools SQL Server data-type rows. `--stream` exercises the production response logic over real loopback HTTP with synthetic inputs: early flushed progress, ready payload, ordinary JSON compatibility and explicit failure events; it does not access candidate data or a real AI service.

Arabic interview questions and hints use Modern Standard Arabic, including CV fallbacks and adaptive questions. Unanswered pending questions can be rephrased while preserving tool names; saved answers remain unchanged and dialect remains acceptable. Arabic speech uses a standard Arabic voice for pure Arabic and a multilingual voice for mixed technical names. Each voice attempt synthesizes the complete question as one audio file, preserving uninterrupted playback. `--speech` checks live rephrasing and produces synthetic Arabic/mixed MP3 samples in the temporary directory.

At 50% or above, candidates can independently choose continued training, job search or expert booking. Unfinished training is not marked complete by unlocking opportunities. A strong report with no evidenced weaknesses retains clearly labelled optional development exercises based on the actual interview questions; these do not invent weaknesses or answer evidence. Existing empty strong plans are populated when opened. Below 50%, unfinished training remains required.
