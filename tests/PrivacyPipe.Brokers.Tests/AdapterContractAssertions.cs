using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;

namespace PrivacyPipe.Brokers.Tests;

/// <summary>Shared assertions for explicit adapter implementations and their synthetic contract tests.</summary>
internal static class AdapterContractAssertions
{
    internal static void HasConsistentResult<T>(AdapterResult<T> result) where T : class
    {
        Assert.IsTrue(Enum.IsDefined(result.Status));
        Assert.IsTrue(Enum.IsDefined(result.Failure));
        if (result.Status == AdapterStatus.Succeeded)
        {
            Assert.IsNotNull(result.Value);
            Assert.AreEqual(AdapterFailure.None, result.Failure);
        }
        else
        {
            Assert.IsNull(result.Value);
            Assert.AreNotEqual(AdapterFailure.None, result.Failure);
        }
    }
}
