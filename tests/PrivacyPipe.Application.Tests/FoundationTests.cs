using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class FoundationTests
{
    [TestMethod]
    public void ApplicationReportsTheExpectedName()
    {
        Assert.AreEqual("PrivacyPipe", ProductInfo.Name);
    }

    [TestMethod]
    public void ApplicationIsInTheExpectedAssembly()
    {
        Assert.AreEqual("PrivacyPipe.Application", typeof(ProductInfo).Assembly.GetName().Name);
    }
}
