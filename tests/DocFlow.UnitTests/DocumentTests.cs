using DocFlow.Domain;

namespace DocFlow.UnitTests;

public class DocumentTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static Document NewDocument(string submitter = "Alex Rivera") =>
        new("Invoice 1001", DocumentCategory.Invoice, "invoice.pdf", "application/pdf", 1234, Hash, "key1", submitter, T0);

    private static Document InReview(string reviewer = "Priya Nair")
    {
        var document = NewDocument();
        document.StartReview(reviewer, T0.AddHours(1));
        return document;
    }

    [Fact]
    public void New_document_is_received_and_has_a_first_history_entry()
    {
        var document = NewDocument();

        Assert.Equal(DocumentStatus.Received, document.Status);
        var entry = Assert.Single(document.Events);
        Assert.Equal("Alex Rivera", entry.Actor);
        Assert.Null(entry.Stamp);
        Assert.Null(document.Decision);
    }

    [Theory]
    [InlineData("", "Alex Rivera", 100)]
    [InlineData("A", "Alex Rivera", 100)]
    [InlineData("Invoice", " ", 100)]
    [InlineData("Invoice", "Alex Rivera", 0)]
    public void New_document_rejects_invalid_input(string title, string submitter, long size)
    {
        Assert.Throws<RuleViolationException>(() =>
            new Document(title, DocumentCategory.Invoice, "a.pdf", "application/pdf", size, Hash, "k", submitter, T0));
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\Users\me\secret.pdf", "secret.pdf")]
    [InlineData("  .hidden.pdf ", "hidden.pdf")]
    [InlineData("na\"me;.pdf", "name.pdf")]
    [InlineData("", "document")]
    [InlineData("///", "document")]
    public void File_names_are_reduced_to_a_safe_leaf_name(string input, string expected)
    {
        Assert.Equal(expected, Document.SanitizeFileName(input));
    }

    [Fact]
    public void Very_long_file_names_are_capped()
    {
        var name = Document.SanitizeFileName(new string('a', 500) + ".pdf");

        Assert.Equal(Document.MaxFileNameLength, name.Length);
        Assert.EndsWith(".pdf", name);
    }

    [Fact]
    public void Happy_path_received_in_review_approved()
    {
        var document = InReview();

        document.Approve("Priya Nair", "Looks good.", T0.AddHours(2));

        Assert.Equal(DocumentStatus.Approved, document.Status);
        Assert.Equal("Priya Nair", document.Reviewer);
        Assert.Equal(3, document.Events.Count);
        var decision = document.Decision!;
        Assert.Equal(DocumentStatus.Approved, decision.To);
        Assert.Equal(T0.AddHours(2), decision.At);
        Assert.NotNull(decision.Stamp);
        Assert.True(document.IsStampValid());
    }

    [Fact]
    public void Reject_requires_a_reason()
    {
        var document = InReview();

        Assert.Throws<RuleViolationException>(() => document.Reject("Priya Nair", "  ", T0.AddHours(2)));
        Assert.Throws<RuleViolationException>(() => document.Reject("Priya Nair", null, T0.AddHours(2)));
        Assert.Equal(DocumentStatus.InReview, document.Status);

        document.Reject("Priya Nair", "Missing signature page.", T0.AddHours(2));
        Assert.Equal(DocumentStatus.Rejected, document.Status);
        Assert.True(document.IsStampValid());
    }

    [Fact]
    public void Submitter_cannot_review_their_own_document()
    {
        var document = NewDocument("Alex Rivera");

        Assert.Throws<RuleViolationException>(() => document.StartReview("  alex RIVERA ", T0.AddHours(1)));
        Assert.Equal(DocumentStatus.Received, document.Status);
    }

    [Fact]
    public void Only_the_assigned_reviewer_can_decide()
    {
        var document = InReview("Priya Nair");

        Assert.Throws<RuleViolationException>(() => document.Approve("Someone Else", null, T0.AddHours(2)));
        Assert.Throws<RuleViolationException>(() => document.Approve("Alex Rivera", null, T0.AddHours(2)));
        Assert.Equal(DocumentStatus.InReview, document.Status);

        document.Approve("priya nair", null, T0.AddHours(2));
        Assert.Equal(DocumentStatus.Approved, document.Status);
    }

    [Fact]
    public void Cannot_decide_before_review_has_started()
    {
        var document = NewDocument();

        Assert.Throws<InvalidStatusTransitionException>(() => document.Approve("Priya Nair", null, T0));
        Assert.Throws<InvalidStatusTransitionException>(() => document.Reject("Priya Nair", "No reason", T0));
    }

    [Fact]
    public void Cannot_start_review_twice()
    {
        var document = InReview();

        Assert.Throws<InvalidStatusTransitionException>(() => document.StartReview("Another Person", T0.AddHours(2)));
        Assert.Equal("Priya Nair", document.Reviewer);
    }

    [Fact]
    public void Decisions_are_final()
    {
        var approved = InReview();
        approved.Approve("Priya Nair", null, T0.AddHours(2));
        Assert.Throws<InvalidStatusTransitionException>(() => approved.Reject("Priya Nair", "Changed my mind", T0.AddHours(3)));
        Assert.Throws<InvalidStatusTransitionException>(() => approved.Approve("Priya Nair", null, T0.AddHours(3)));
        Assert.Equal(DocumentStatus.Approved, approved.Status);

        var rejected = InReview();
        rejected.Reject("Priya Nair", "Not valid.", T0.AddHours(2));
        Assert.Throws<InvalidStatusTransitionException>(() => rejected.Approve("Priya Nair", null, T0.AddHours(3)));
    }

    [Fact]
    public void Version_increases_with_every_transition()
    {
        var document = NewDocument();
        Assert.Equal(0, document.Version);

        document.StartReview("Priya Nair", T0.AddHours(1));
        document.Approve("Priya Nair", null, T0.AddHours(2));

        Assert.Equal(2, document.Version);
    }

    [Fact]
    public void Failed_transitions_leave_no_trace()
    {
        var document = NewDocument();
        var events = document.Events.Count;

        Assert.ThrowsAny<DomainException>(() => document.Approve("Priya Nair", null, T0));

        Assert.Equal(events, document.Events.Count);
        Assert.Equal(0, document.Version);
    }
}
