namespace SpeakUp.Models;

internal static class EnglishPracticeQuestions
{
    public static IReadOnlyList<string> ForType(string? type) => type switch
    {
        "technical" => Technical,
        "behavioral" => Hr,
        "job_specific" => JobSpecific,
        _ => All
    };

    public static IReadOnlyList<string> Hr { get; } =
    [
        "What drew you to this role, and which part of your experience makes it a good fit?",
        "What kind of work keeps you motivated when a task becomes difficult?",
        "Tell me about feedback that changed how you approached your work.",
        "Describe a disagreement with a teammate and how you worked through it.",
        "Tell me about a time you had to adapt when plans changed unexpectedly.",
        "How did you decide what to prioritize when several deadlines competed?",
        "Describe a mistake you made and one thing you changed afterward.",
        "What is one strength you would rely on in this role, and when have you used it?",
        "Tell me about a time you helped a teammate who was stuck.",
        "What would you do if you were given a task with an unfamiliar tool and a short deadline?",
        "Describe a time you had to explain a difficult point to someone with a different perspective.",
        "What have you done recently to keep learning in your field?",
        "Tell me about a goal you set for yourself and how you tracked progress toward it.",
        "Describe a situation where you had to ask for help. What did you do first?",
        "Tell me about a time you took responsibility for work beyond your assigned part.",
        "What kind of feedback or support helps you do your best work?",
        "Describe a time you had to rebuild trust or coordination within a team.",
        "What would you want to learn in your first few months in this role?",
        "Tell me about a situation where you stayed calm under pressure.",
        "What would you like your next step to be, and why is this role part of it?",
        "How would you handle a priority change after you had already started a task?",
        "What questions would help you decide whether this role and team are right for you?"
    ];

    public static IReadOnlyList<string> Technical { get; } =
    [
        "Walk me through a technical decision you made in a project and the trade-off you accepted.",
        "How would you investigate a bug that appears only for some users?",
        "What checks would you add before releasing a change to production?",
        "Tell me how you chose a data structure or storage approach for a feature.",
        "How would you test an API when you do not control one of its dependencies?",
        "Describe a performance problem you found and how you measured the improvement.",
        "How would you protect a feature that handles sensitive user input?",
        "Explain how you would split a large feature into smaller, reviewable changes.",
        "What would make you choose an existing library over writing the code yourself?",
        "How do you decide whether a test belongs at the unit, integration, or end-to-end level?",
        "Describe how you would diagnose a failure that you cannot reproduce locally.",
        "How would you handle two services that disagree about the shape of an API response?",
        "What would you monitor after deploying a change to a high-traffic feature?",
        "How do you keep a database change safe when older application versions are still running?",
        "Tell me about a technical concept or tool you learned and how you applied it.",
        "How would you review a pull request that works but is difficult to maintain?",
        "What are the risks of caching this data, and how would you keep it fresh?",
        "How would you explain the limits of a proposed technical solution to a non-technical teammate?"
    ];

    public static IReadOnlyList<string> JobSpecific { get; } =
    [
        "Which responsibility in this job posting would take the most preparation for you, and how would you approach it?",
        "Choose one requirement from the posting and connect it to a project or experience on your CV.",
        "What would you aim to understand about the team before taking ownership of the first assignment?",
        "Which part of the role would you expect to handle independently, and where would you seek early feedback?",
        "If the main responsibility described in the posting became urgent, how would you plan your first steps?",
        "What evidence from your experience best shows that you can handle this role's main requirement?",
        "Which requirement in the posting would you want to strengthen during your first three months?",
        "How would you measure whether your work is meeting the expectations of this role?"
    ];

    public static IReadOnlyList<string> All { get; } =
    [
        "Introduce yourself and connect your experience to this role.",
        "What drew you to this role and what do you hope to learn?",
        "Describe an achievement and explain what you contributed.",
        "Walk me through a challenge and how you addressed it.",
        "Tell me about a team goal and your part in reaching it.",
        "Which skill would you develop first in this role and why?",
        "Describe a decision you made using data. How did you check its quality?",
        "How do you prioritize two assignments with the same deadline?",
        "Describe a mistake and what you changed after finding it.",
        "Tell me about a disagreement you helped resolve.",
        "How do you begin a task when the requirements are unclear?",
        "Explain an important concept from your field to a new colleague.",
        "How did you respond to constructive feedback?",
        "How would you learn what the team needs in your first week?",
        "Tell me about a time you had to change your plan midway through a project.",
        "How have you solved a problem with limited resources?",
        "How would you discuss an unrealistic deadline?",
        "What criteria do you use when comparing two solutions?",
        "Give an example of an improvement you initiated.",
        "What do you check before you hand over your work?",
        "Tell me how you explained a difficult decision to a client or colleague.",
        "Describe a tool you learned quickly and how you applied it.",
        "How do you distinguish a successful project from a finished one?",
        "What do you do when evidence disproves your initial assumption?",
        "How did you pitch an idea and respond to the team's feedback?",
        "Tell me about work you took on outside your regular responsibilities.",
        "How do you handle a request that conflicts with existing priorities?",
        "When would you pilot an idea before rolling it out?",
        "How do you document work so someone else can continue it?",
        "Describe how you helped a colleague get unstuck.",
        "How do you decide between using an existing tool and building one?",
        "What risks do you check for before starting a large assignment?",
        "Tell me when a result differed from your forecast. What did you learn?",
        "How did you respond when project requirements changed?",
        "How do you balance speed with accuracy?",
        "How do you investigate a problem you cannot reproduce?",
        "Describe how you led one part of a project and reported progress.",
        "What would you ask to understand who will use your work?",
        "How would you measure your success after three months in this position?",
        "What would you like to ask about the team or the position?"
    ];
}
