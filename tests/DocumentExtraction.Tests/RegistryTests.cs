using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Template;
using DocumentExtraction.Processing;

namespace DocumentExtraction.Tests
{
    /// <summary>
    /// Types are looked up by name in explicit lists. These tests compare the lists with the types that exist, so a new
    /// class left off a list, or a namespace rename, fails here instead of being skipped silently at run time.
    /// </summary>
    [TestFixture]
    public sealed class RegistryTests
    {
        private static IEnumerable<Type> Concrete(Type baseType) =>
            baseType.Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && t != baseType && baseType.IsAssignableFrom(t));

        [Test]
        public void EveryLogicClassIsRegisteredUnderItsOwnName()
        {
            Assert.That(LogicClassResolver.AvailableCoreClasses, Is.EquivalentTo(Concrete(typeof(BaseLogicClass)).Select(t => t.Name)));
            foreach (string name in LogicClassResolver.AvailableCoreClasses)
                Assert.That(LogicClassResolver.CreateInstance(name)!.GetType().Name, Is.EqualTo(name));
            Assert.That(LogicClassResolver.CreateInstance("System.String"), Is.Null);
        }

        [Test]
        public void EverySectionTypeIsFoundByName()
        {
            foreach (var type in Concrete(typeof(InvoiceSection)))
                Assert.That(InvoicePageTemplate.SectionTypeByName(type.Name), Is.EqualTo(type), type.Name);
            Assert.That(InvoicePageTemplate.SectionTypeByName("NoSuchSection"), Is.Null);
        }

        [Test]
        public void TemplateXmlSavedUnderTheOldNamespacesStillLoads()
        {
            var template = InvoicePageTemplate.BuildDefaultTemplate("INVOICE");
            template.Title = "Old template";
            string current = template.ToXml();
            string legacy = current
                .Replace("DocumentExtraction.Pdf.Template", "InvoiceRipper.Template")
                .Replace("DocumentExtraction.Domain.Shared.Helpers", "InvoiceRipper.Common");
            Assert.That(legacy, Does.Not.Contain("DocumentExtraction").And.Contain("InvoiceRipper.Common"));

            Assert.That(TemplateXmlCompatibility.Upgrade(legacy), Is.EqualTo(current));
            Assert.That(InvoicePageTemplate.BuildTemplateFromXml(legacy)?.Title, Is.EqualTo("Old template"));
        }
    }
}