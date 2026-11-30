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

1. In SQL Server Management Studio, connect to `localhost`. Run `SQLQuery1.sql` only if the `SpeakUpAI` database does not exist. Run `Sql/MvcSetup.sql`, `Sql/AdminSetup.sql`, `Sql/ExpertSetup.sql`, `Sql/EmployerSetup.sql`, and `Sql/JobSeekerSetup.sql` in that order to prepare the existing database.
2. For a named SQL Server instance or a different database, put your connection string in `ConnectionStrings:SpeakUp` in `appsettings.Local.json`, or set the `ConnectionStrings__SpeakUp` environment variable.
3. From the repository folder, start the MVC project.

   ```powershell
   dotnet run --project SpeakUp.csproj --urls http://localhost:5050
   ```

4. Open [SpeakUp](http://localhost:5050). In the sign-up form, choose Job seeker, Employer, or Expert to open the corresponding workspace.

The sample SQL accounts have placeholder password hashes. To enable a sample account, set its password locally. The command prompts for the password.

```powershell
dotnet run --project SpeakUp.csproj -- --set-password admin@speakup.example.com
```

Sample employer and expert accounts are `sara.hr@example.com` and `maya.expert@example.com`. The sign-in form routes each account to its own workspace.

### Admin workspace

Sign in as an admin and open `/Admin/admin.html`. The existing admin screens read and update the SQL records for users, interviews, question bank and preview, interview options, scoring, schedules, the CV review queue, site content, access controls and platform settings.

The dashboard has interview filters, status and type charts, a paged details table, CSV export, and Quick Actions with summaries across the admin workspace.

Question previews use the saved question bank. Report regeneration uses saved answers and, when published and applicable, the scoring criteria. Notifications are delivered inside SpeakUp. Email reset is deferred.

### Project structure

- `Controllers` handles page requests and ordinary HTML form submissions.
- `Models` contains the data models and parameterized SQL queries.
- `Views` contains the original screens as Razor views.
- `wwwroot` contains the CSS, JavaScript, and video.

Account registration, sign-in, all three role workspaces, and the admin workspace use SQL Server.

### Job seeker workspace

Practice questions come from the local question bank. Practice sessions, written answers, recordings, reports and training progress are saved to SQL Server. Typed-answer scores measure response length. Voice answers can be played back from the report. Due reminders appear in SpeakUp when the candidate visits the workspace.

The CV analyzer reads text-based PDF, DOCX, and UTF-8 TXT files. It compares the CV text against the job description and saves keyword matches and formatting suggestions. The existing job and expert booking screens use their own SQL workflows.

### Expert workspace

Use the expert account to edit its public profile, set weekly hours, and block dates. A signed-in job seeker can request an available time from Find Experts. The expert can accept or decline the request, save an HTTPS meeting link, and add notes for a completed session. My Sessions reflects those changes. Reviews come from the saved review records and earnings show the recorded values of completed sessions.

### Employer workspace

Save a company profile, publish a job, and follow applications in Applicants and Recruitment Pipeline. Interview invitations and responses appear in SpeakUp. Candidate matching uses saved skills and scores. The CV preview uses saved text and downloads use the original upload when available. Invite an existing employer account through Settings to share access to the company hiring workspace.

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

- Integrate AI services for CV analysis and interview feedback.
- Add voice recording and speech analysis.
- Develop real-time interview simulations.
- Generate personalized interview questions.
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
