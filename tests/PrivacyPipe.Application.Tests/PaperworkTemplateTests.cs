using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Paperwork;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class PaperworkTemplateTests
{
    [TestMethod]
    public void PreviewShowsMissingAndManualFieldsWithoutInventingContents()
    {
        Guid id = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var action = new PendingActionDetail(new(id, new(Guid.NewGuid()), new(Guid.NewGuid()), PendingActionKind.Paperwork,
            PendingActionStatus.Pending, now.AddDays(1), 1), new(Guid.NewGuid()), now, null, null,
            new("fictional-site"), BrokerChannelKind.OptOutForm, "https://paperwork.fixture.invalid/");
        const string name = "Synthetic Private Name";
        var draft = PaperworkTemplates.Render(action, new ProfileDetails(name));
        Assert.AreEqual(PaperworkTemplate.RemovalRequest, draft.Template);
        Assert.AreEqual(FieldReadiness.Missing, draft.Fields.Single(f => f.Field == PaperworkField.ReplyEmail).Readiness);
        Assert.AreEqual(FieldReadiness.ManualApprovalRequired, draft.Fields.Single(f => f.Field == PaperworkField.Signature).Readiness);
        Assert.DoesNotContain(name, JsonSerializer.Serialize(draft));
        Assert.Contains("manual, not supplied", draft.Preview);
        var verification = PaperworkTemplates.Render(action with
        {
            Notice = action.Notice with { Kind = PendingActionKind.SensitiveDocument },
            Evidence = EvidenceId.New()
        }, new ProfileDetails(name, email: "fictional@example.invalid"));
        Assert.AreEqual(FieldReadiness.ManualApprovalRequired, verification.Fields.Single(f => f.Field == PaperworkField.IdentityDocument).Readiness);
        Assert.DoesNotContain("fictional@example.invalid", JsonSerializer.Serialize(verification));
        Assert.DoesNotContain("https://", verification.Preview);
    }
}
