# Setup and configuration

[← Back to the README](../README.md)

### Prerequisites

- .NET 10 SDK
- SQL Server (the default local Windows instance is configured in `appsettings.json`)
- A modern web browser.

### Installation

1. In SQL Server Management Studio, connect to `localhost`. Run `SQLQuery1.sql` only if the `SpeakUpAI` database does not exist. Then run these scripts from `Sql/` in this order (back up an existing database first):

   1. `MvcSetup.sql`
   2. `AdminSetup.sql`
   3. `ExpertSetup.sql`
   4. `EmployerSetup.sql`
   5. `ApplicationJourneySetup.sql`
   6. `JobSeekerSetup.sql`
   7. `PublishedSessionsSetup.sql`
   8. `PreparationThreshold50.sql`
   9. `NotificationEmailDelivery.sql`
   10. `SeekerSubscriptionsSetup.sql`
   11. `AdminAuditSetup.sql`
   12. `WorkspaceSubscriptionsSetup.sql`

   `ApplicationJourneySetup` must run before `JobSeekerSetup`, which creates a view that depends on it.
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

SpeakUp uses `.venv` in its content root when available. If Python is installed elsewhere, set `EdgeTts__Python` to its executable. English defaults to `en-US-JennyNeural` and Arabic to `ar-EG-SalmaNeural`. Set `EdgeTts__Voices__ar` or `EdgeTts__Voices__en` to change either voice. For a custom interview language, set the voice under its language code.

When reading is enabled, the room prepares audio for the first question in the lobby and prepares each follow-up while loading the next question. Arabic questions use the selected Arabic voice in one continuous pass, including English project or tool names. If that voice fails, the whole question is retried with the multilingual fallback configured by `EdgeTts__ArabicMixedVoice`. Set `EdgeTts__ArabicRate` to change the Arabic speaking speed (default `-6%`). A failed voice attempt is limited to 12 seconds so the fallback can run within the overall deadline. English questions use the English locale selected for the interview. Questions stay hidden until their audio is decoded and ready.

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

### Cancelling a subscription

Every paid monthly plan (job seeker, employer, expert) can be cancelled from its plans page. Within 24 hours of payment confirmation the payment is marked `refunded`; later there is no refund. Pro ends immediately in both cases. Refunds are recorded inside SpeakUp only: the JoPACC sandbox adapter sends no refund request. Existing databases must rerun `SeekerSubscriptionsSetup.sql` and `WorkspaceSubscriptionsSetup.sql` to allow the `refunded` status.

### MEPS test gateway (development only)

MEPS sits beside JoPACC on every checkout page. It uses the MEPS hosted payment page with a Profile ID and Server Key (PayTabs PT2 style API). It turns on only in Development, with the three values stored outside the repository. Use a **Test** profile only: the app cannot tell a test key from a live one.

```powershell
dotnet user-secrets set "Meps:BaseUrl" "https://<MEPS API host>" --project SpeakUp.csproj
```

```powershell
dotnet user-secrets set "Meps:ProfileId" "<profile id>" --project SpeakUp.csproj
```

```powershell
dotnet user-secrets set "Meps:ServerKey" "<test server key>" --project SpeakUp.csproj
```

The host must be HTTPS under `mepspay.com` or `paytabs.com`. The Client Key and SDK keys are not used. Run the app on its `https://` address, because the gateway requires an HTTPS return URL. No database change is needed: MEPS attempts use mode `sandbox` with a `MEPS-` order ID. Refunds are recorded inside SpeakUp only.

### Job seeker subscriptions (development preview)

Open /JobSeeker/Subscriptions from Plans & subscriptions in the job seeker navigation.
Run Sql/SeekerSubscriptionsSetup.sql on the local SpeakUpAI database (additive migration).
Free and Pro monthly quotas and the one-time 7-day trial are defined in SeekerSubscriptionPolicy. Pro is 20 JOD/month with 7 interviews; a single interview is 5 JOD and adds one test interview credit without activating Pro. Credits are not consumed while quota enforcement is disabled. Newly registered job seekers receive a pending SeekerPlanOnboarding row; after their first confirmed successful sign-in they see the optional plans page once. Existing accounts and other roles are unaffected; continuing free is always available. Trial activation requires payment method verification. For local development only, the user types the provided fictional test cardholder, number, expiry and CVV. Input fields are nameless, no real details are submitted, and the browser submits only synthetic test markers after matching the exact fixture. The server rejects missing/invalid markers for both demo trial and paid demo. This is not payment-provider verification; all demo activation remains Development-only. The trial is blocked in non-development and CliQ sandbox mode until a real hosted card-verification integration is available. No charge or automatic renewal.
The platform records completed usage; no existing AI endpoint enforces quotas, and all existing reports and services remain available. The LinkedIn allowance refers to the existing CV/company research flow, not an external personal-profile product.
Checkout defaults to a local, explicitly labelled demo. Enable SeekerSubscriptions:EnableJoPaccSandbox only in Development to test the known JoPACC PIS sandbox (DOMESTIC.CLIQ initiation, status, confirmation). Never enable a real payment using this test adapter. It does not use or transfer bank credentials. A sandbox confirmation is only a test entitlement; it is not proof of real settlement. No autopay, renewals or scheduled charge. A failed or uncertain transaction is not automatically resent or considered paid. A production merchant integration and verified settlement contract, plus transactional quota reservations and the required-first-journey exemptions, must be reviewed before enabling real charges or quota enforcement.

## Sign up by account type

Run the current `Sql/MvcSetup.sql` and `Sql/ExpertSetup.sql` on existing databases. They add the company email and let expert profiles store Arabic text. Both are safe to run again. Until then sign-up still works, but the company email is not saved and Arabic expert titles are stored as question marks.
