using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Workflows;
using Temporalio.Converters;
using Temporalio.Exceptions;

namespace PrivacyPipe.Workflows.Tests;

[TestClass]
public sealed class FailureRedactionTests
{
    [TestMethod]
    public void FailureTextAndDetailsAreNotSerialized()
    {
        var converter = new RedactedFailureConverter();
        var failure = converter.ToFailure(new ApplicationFailureException("Synthetic sensitive text",
            "FixtureFailure", nonRetryable: true, details: ["synthetic-detail"]), DataConverter.Default.PayloadConverter);
        Assert.AreEqual("Local workflow failure.", failure.Message);
        Assert.AreEqual("", failure.StackTrace);
        Assert.IsNull(failure.ApplicationFailureInfo.Details);
        Assert.AreEqual("FixtureFailure", failure.ApplicationFailureInfo.Type);
        Assert.IsTrue(failure.ApplicationFailureInfo.NonRetryable);
    }
}
