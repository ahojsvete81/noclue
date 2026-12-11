namespace NoClue.Api.Data;

// Knowledge-base intake: a company document is uploaded (KbSource), the reader agent proposes entries from it
// (KbSuggestion, each with a verbatim quote), and a person approves them. Only approved entries reach the knowledge
// base (KbDocument / KbProject) and with it the proposals. See Agents/KbReader.cs and Endpoints/KbIngestEndpoints.cs.

/// <summary>An uploaded company document. The extracted text is kept: every suggestion's quote is checked against it.</summary>
public class KbSource
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int PageCount { get; set; }
    public string Text { get; set; } = "";          // extracted text; pages marked as "[page N]"
    public string UploadedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = KbSourceStatus.Reading;
    public string Summary { get; set; } = "";       // one sentence by the reader: what the document is
    public string? Error { get; set; }
    public DateTime? ReadAt { get; set; }
}

public static class KbSourceStatus
{
    public const string Reading = "reading";   // the reader agent is working
    public const string Review = "review";     // suggestions wait for a person
    public const string Done = "done";         // every suggestion is decided
    public const string Failed = "failed";
}

/// <summary>One entry the reader proposes from a source.</summary>
public class KbSuggestion
{
    public int Id { get; set; }
    public int SourceId { get; set; }
    public string Kind { get; set; } = KbKind.Fact;
    public string Area { get; set; } = "";          // KbAreas key
    public string Topic { get; set; } = "";         // KbAreas topic key, or ""
    public string Title { get; set; } = "";
    /// <summary>fact: the statement as a full sentence. text: the passage. reference: the project summary.</summary>
    public string Content { get; set; } = "";
    public string Scope { get; set; } = "";         // the company the entry is about
    public DateOnly? AsOf { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public string DocType { get; set; } = "";       // text only: KbDocument.Type to store it as
    // reference only
    public string Customer { get; set; } = "";
    public string Industry { get; set; } = "";
    public int? Year { get; set; }
    public List<string> Technologies { get; set; } = [];
    public string Outcome { get; set; } = "";

    public string Quote { get; set; } = "";         // verbatim excerpt of the source that proves the entry
    public int Page { get; set; }                   // page of the quote, 0 when unknown
    /// <summary>Null when the engine found the quote and every number in the source; otherwise what to check.</summary>
    public string? Warning { get; set; }

    public string Match { get; set; } = KbMatch.New;
    public string? MatchRef { get; set; }           // "kb_document:12" | "kb_project:3"
    public string? MatchNote { get; set; }          // what the existing entry says
    /// <summary>Approving overwrites the matched entry (same kind of record) instead of adding a new one.</summary>
    public bool MatchReplaces { get; set; }

    public string Status { get; set; } = KbSuggestionStatus.Proposed;
    public string? TargetRef { get; set; }          // the knowledge-base entry written on approval
    public string DecidedBy { get; set; } = "";
    public DateTime? DecidedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class KbKind
{
    public const string Fact = "fact";             // one checkable statement → KbDocument of type "fact"
    public const string Text = "text";             // a reusable passage → KbDocument of its DocType
    public const string Reference = "reference";   // a past project → KbProject
    public static readonly string[] All = [Fact, Text, Reference];
}

public static class KbMatch
{
    public const string New = "new";
    public const string Same = "same";         // the knowledge base already says this
    public const string Changed = "changed";   // the knowledge base says something else about the same thing
}

public static class KbSuggestionStatus
{
    public const string Proposed = "proposed";
    public const string Known = "known";       // already in the knowledge base; nothing to do unless the person wants it anyway
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

public sealed record KbTopic(string Key, string Label);

/// <param name="Priority">1 = needed in almost every tender, 2 = often, 3 = nice to have.</param>
/// <param name="Tags">Tags an entry of this area gets; section types boost knowledge search by them (SectionConfig.KnowledgeTags).</param>
/// <param name="Target">For areas counted in records (references, people): how many make the area well covered.</param>
public sealed record KbArea(string Key, string Title, string Hint, int Priority, string[] Tags, KbTopic[] Topics, int Target = 0);

/// <summary>
/// What a proposal needs to know about the company, as areas and topics. It mirrors the checklist sent to the company
/// teams (.knowlage/what-we-need-from-ardelin.md): the reader files entries under it and the overview shows what is missing.
/// </summary>
public static class KbAreas
{
    public static readonly KbArea[] All =
    [
        new("company", "Company basics", "Legal name, registration and VAT numbers, address, who may sign bids.", 1, ["company_profile"],
        [
            new("legal_name", "Full legal name"), new("registration_number", "Registration number"), new("vat", "VAT number and status"),
            new("address", "Registered office address"), new("register_extract", "Commercial register extract"),
            new("signatories", "Who may sign bids"), new("ownership", "Ownership and group structure"),
            new("offices", "Founding year, offices, countries"), new("profile_text", "Company profile text"),
        ]),
        new("numbers", "Key numbers", "Turnover, employees, insurance — each with a date and proof.", 1, ["company_profile"],
        [
            new("turnover", "Annual turnover, last 3 years"), new("employees", "Number of employees"),
            new("insurance", "Liability insurance"), new("financial_statements", "Financial statements"),
        ]),
        new("certificates", "Certificates and partnerships", "ISO certificates, vendor partner status, data protection.", 1, ["certificate", "partnership", "security"],
        [
            new("company_certificates", "Company certificates (ISO …)"), new("partnerships", "Vendor partnerships"),
            new("data_protection", "Data protection and security"),
        ]),
        new("references", "References", "Past projects we can show: customer, what we built, results.", 1, ["reference"], [], Target: 10),
        new("people", "People and CVs", "The people named in bids: role, skills, certifications, short CV.", 1, ["company_profile", "cv"], [], Target: 10),
        new("positions", "Standard bid positions", "Our default answers: offer validity, payment terms, liability, warranty.", 1, ["terms"],
        [
            new("offer_validity", "Offer validity"), new("payment_terms", "Payment terms"), new("liability_cap", "Liability cap"),
            new("warranty", "Warranty"), new("penalties", "Contract penalties"), new("guarantees", "Retention and guarantees"),
            new("governing_law", "Law and courts"), new("ip", "Intellectual property and licences"),
            new("subcontractors", "Subcontractors"), new("variant_offers", "Variant offers"), new("exception_approvers", "Who approves exceptions"),
        ]),
        new("service", "Service and support terms", "Support model and hours, response times, availability, backup.", 2, ["method", "terms"],
        [
            new("support_model", "Support model (L1 / L2 / L3)"), new("support_hours", "Support hours"),
            new("response_times", "Response and fix times"), new("availability", "Availability we can promise"),
            new("backup_recovery", "Backup and recovery (RPO / RTO)"), new("hypercare", "Hypercare after go-live"),
        ]),
        new("delivery", "How we deliver", "Approved standard texts: delivery approach, governance, testing, handover.", 2, ["method"],
        [
            new("delivery_approach", "Delivery approach"), new("governance", "Project governance"), new("testing", "Testing and quality"),
            new("handover", "Documentation, training and handover"), new("risk_management", "Risk management"), new("exit", "Exit and handover to another supplier"),
        ]),
        new("rates", "Prices and rates", "Internal only: day rates, discount rules, travel and expenses.", 2, ["rate_card"],
        [
            new("day_rates", "Day rates per role and country"), new("discount_rules", "Discount rules"), new("travel", "Travel and expenses"),
        ]),
        new("templates", "Templates and examples", "Cover letters, standard declarations, parts of proposals we won.", 3, ["template"],
        [
            new("cover_letter", "Cover letter template"), new("declarations", "Standard declarations"), new("winning_parts", "Parts of proposals we won"),
        ]),
    ];

    public static KbArea? Find(string? key) => All.FirstOrDefault(a => a.Key == key);

    /// <summary>Types a text entry may be stored as (KbDocument.Type).</summary>
    public static readonly string[] TextTypes = ["company_profile", "terms", "certificate", "method", "rate_card", "template", "cv", "reference", "security"];

    /// <summary>Area and topic of a knowledge-base document: its own when it came from a source, else by its type.</summary>
    public static (string Area, string? Topic) Of(KbDocument d)
    {
        if (Find(d.Area) is { } a) return (a.Key, d.Topic);
        return d.Type switch
        {
            "company_profile" => ("company", "profile_text"),
            "certificate" => ("certificates", null),
            "security" => ("certificates", "data_protection"),
            "reference" => ("references", null),
            "cv" => ("people", null),
            "terms" => ("positions", null),
            "rate_card" => ("rates", "day_rates"),
            "risk" => ("delivery", "risk_management"),
            "template" => ("templates", null),
            KbDocument.WinningSection => ("templates", "winning_parts"),
            _ => ("delivery", null),
        };
    }

    /// <summary>The area a suggestion falls back to when the reader gave none that exists.</summary>
    public static string Default(string kind, string docType) => kind == KbKind.Reference ? "references"
        : kind == KbKind.Text ? Of(new KbDocument { Type = docType }).Area
        : "company";
}
