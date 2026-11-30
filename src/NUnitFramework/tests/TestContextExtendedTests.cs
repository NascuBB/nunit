// Copyright (c) Charlie Poole, Rob Prouse and Contributors. MIT License - see LICENSE.txt

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework.Constraints;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace NUnit.Framework.Tests
{
    [TestFixture]
    public class TestContextExtendedTests
    {
        [Test]
        public void TestDirectory_FallsBackToCallingAssembly_WhenTestHasNoTypeInfo()
        {
            var context = new TestContext(new TestExecutionContext { CurrentTest = new StubTest("NoTypeInfo") });

            Assert.That(context.TestDirectory, Is.EqualTo(AssemblyHelper.GetDirectoryName(typeof(TestContextExtendedTests).Assembly)));
        }

        [Test]
        public void WorkDirectory_Throws_WhenAccessedBeforeItIsInitialized()
        {
            string? originalWorkDirectory = TestContext.DefaultWorkDirectory;
            try
            {
                TestContext.DefaultWorkDirectory = null;
                var context = new TestContext(new TestExecutionContext());

                Assert.That(() => context.WorkDirectory,
                    Throws.InvalidOperationException.With.Message.Contains("DefaultTestAssemblyBuilder.Build"));
            }
            finally
            {
                TestContext.DefaultWorkDirectory = originalWorkDirectory;
            }
        }

        [Test]
        public void Random_IsReproducibleForTheSameSeed()
        {
            var first = CreateContext(seed: 1234);
            var second = CreateContext(seed: 1234);
            var other = CreateContext(seed: 4321);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first.Random, Is.SameAs(first.Random), "The randomizer must be created once per context");
                Assert.That(NextValues(first.Random), Is.EqualTo(NextValues(second.Random)));
                Assert.That(NextValues(CreateContext(seed: 1234).Random), Is.Not.EqualTo(NextValues(other.Random)));
            }

            static TestContext CreateContext(int seed) =>
                new(new TestExecutionContext { CurrentTest = new StubTest("Seeded") { Seed = seed } });

            static int[] NextValues(Randomizer random) => Enumerable.Range(0, 5).Select(_ => random.Next()).ToArray();
        }

        [Test]
        public void TestAdapter_ReturnsNullTypeInformation_WhenTestHasNoTypeInfo()
        {
            var adapter = new TestContext.TestAdapter(new StubTest("NoTypeInfo"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(adapter.Name, Is.EqualTo("NoTypeInfo"));
                Assert.That(adapter.Namespace, Is.Null);
                Assert.That(adapter.DisplayName, Is.Null);
                Assert.That(adapter.Type, Is.Null);
                Assert.That(adapter.MethodName, Is.Null);
                Assert.That(adapter.ExpectedResult, Is.Null);
            }
        }

        [Test]
        public void TestAdapter_DescribesTheCurrentTest()
        {
            var adapter = TestContext.CurrentContext.Test;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(adapter.Namespace, Is.EqualTo(typeof(TestContextExtendedTests).Namespace));
                Assert.That(adapter.Type, Is.EqualTo(typeof(TestContextExtendedTests)));
                Assert.That(adapter.DisplayName, Is.EqualTo(nameof(TestContextExtendedTests)));
                Assert.That(adapter.MethodName, Is.EqualTo(nameof(TestAdapter_DescribesTheCurrentTest)));
                Assert.That(adapter.ExpectedResult, Is.Null);
            }
        }

        [TestCase(ExpectedResult = 42)]
        public int TestAdapter_ExposesExpectedResultOfTestCase()
        {
            Assert.That(TestContext.CurrentContext.Test.ExpectedResult, Is.EqualTo(42));
            return 42;
        }

        [TestCaseSource(nameof(WriteCases))]
        [SetCulture("en-US")]
        public void Write_AppendsFormattedValueToTestOutput(Action write, string expected)
        {
            Assert.That(CaptureOutput(write), Is.EqualTo(expected));
        }

        [TestCaseSource(nameof(WriteLineCases))]
        [SetCulture("en-US")]
        public void WriteLine_AppendsFormattedValueAndNewLineToTestOutput(Action writeLine, string expected)
        {
            Assert.That(CaptureOutput(writeLine), Is.EqualTo(expected + Environment.NewLine));
        }

        [Test]
        public void AddFormatter_IsUsedInFailureMessages_OnlyWithinTheCurrentContext()
        {
            var formattedValues = new List<object?>();
            string failureMessage;

            using (new TestExecutionContext.IsolatedContext())
            {
                TestContext.AddFormatter<Money>(value =>
                {
                    formattedValues.Add(value);
                    return $"<{((Money)value).Amount} EUR>";
                });

                failureMessage = Assert.Throws<AssertionException>(() => Assert.That(new Money(5), Is.EqualTo(new Money(7))))!.Message;
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failureMessage, Does.Contain("<7 EUR>").And.Contain("<5 EUR>"));
                Assert.That(formattedValues, Does.Contain(new Money(5)).And.Contain(new Money(7)));
                Assert.That(MsgUtils.FormatValue(new Money(5)), Does.Not.Contain("EUR"), "The formatter must not leak out of its context");
            }
        }

        private static string CaptureOutput(Action write)
        {
            using (new TestExecutionContext.IsolatedContext())
            {
                write();
                return TestExecutionContext.CurrentContext.CurrentResult.Output;
            }
        }

#pragma warning disable NUnit1033 // These tests cover the Write methods on TestContext themselves
        private static IEnumerable<TestCaseData> WriteCases()
        {
            yield return Case("Write_Bool", () => TestContext.Write(true), "True");
            yield return Case("Write_Char", () => TestContext.Write('x'), "x");
            yield return Case("Write_CharArray", () => TestContext.Write(new[] { 'a', 'b', 'c' }), "abc");
            yield return Case("Write_NullCharArray", () => TestContext.Write((char[]?)null), string.Empty);
            yield return Case("Write_Double", () => TestContext.Write(1.5), "1.5");
            yield return Case("Write_Float", () => TestContext.Write(2.5f), "2.5");
            yield return Case("Write_Decimal", () => TestContext.Write(12.34m), "12.34");
            yield return Case("Write_Int", () => TestContext.Write(-42), "-42");
            yield return Case("Write_Long", () => TestContext.Write(9_000_000_000L), "9000000000");
            yield return Case("Write_UInt", () => TestContext.Write(4_000_000_000u), "4000000000");
            yield return Case("Write_ULong", () => TestContext.Write(ulong.MaxValue), "18446744073709551615");
            yield return Case("Write_Object", () => TestContext.Write(new Money(3)), "Money { Amount = 3 }");
            yield return Case("Write_FormatOneArg", () => TestContext.Write("[{0}]", 1), "[1]");
            yield return Case("Write_FormatTwoArgs", () => TestContext.Write("{0}+{1}", 1, 2), "1+2");
            yield return Case("Write_FormatThreeArgs", () => TestContext.Write("{0}{1}{2}", "a", "b", "c"), "abc");
            yield return Case("Write_FormatParamsArgs", () => TestContext.Write("{0}-{1}-{2}-{3}", 1, 2, 3, 4), "1-2-3-4");
        }

        private static IEnumerable<TestCaseData> WriteLineCases()
        {
            yield return Case("WriteLine_Bool", () => TestContext.WriteLine(false), "False");
            yield return Case("WriteLine_Char", () => TestContext.WriteLine('y'), "y");
            yield return Case("WriteLine_CharArray", () => TestContext.WriteLine(new[] { 'x', 'y' }), "xy");
            yield return Case("WriteLine_Double", () => TestContext.WriteLine(0.25), "0.25");
            yield return Case("WriteLine_Float", () => TestContext.WriteLine(-1.5f), "-1.5");
            yield return Case("WriteLine_Decimal", () => TestContext.WriteLine(1000.5m), "1000.5");
            yield return Case("WriteLine_Int", () => TestContext.WriteLine(7), "7");
            yield return Case("WriteLine_Long", () => TestContext.WriteLine(long.MinValue), "-9223372036854775808");
            yield return Case("WriteLine_UInt", () => TestContext.WriteLine(uint.MaxValue), "4294967295");
            yield return Case("WriteLine_ULong", () => TestContext.WriteLine(10UL), "10");
            yield return Case("WriteLine_Object", () => TestContext.WriteLine(new Money(8)), "Money { Amount = 8 }");
            yield return Case("WriteLine_FormatOneArg", () => TestContext.WriteLine("<{0}>", "a"), "<a>");
            yield return Case("WriteLine_FormatTwoArgs", () => TestContext.WriteLine("{0}/{1}", 3, 4), "3/4");
            yield return Case("WriteLine_FormatThreeArgs", () => TestContext.WriteLine("{0}:{1}:{2}", 1, 2, 3), "1:2:3");
            yield return Case("WriteLine_FormatParamsArgs", () => TestContext.WriteLine("{0}{1}{2}{3}", "w", "x", "y", "z"), "wxyz");
        }
#pragma warning restore NUnit1033

        private static TestCaseData Case(string name, Action write, string expected) =>
            new TestCaseData(write, expected).SetName(name);

        private sealed record Money(int Amount);

        /// <summary>
        /// A stub test which has no type information, as is the case while tests are being loaded.
        /// </summary>
        private sealed class StubTest : Test
        {
            public StubTest(string name)
                : base(name)
            {
            }

            public override object?[] Arguments => Array.Empty<object?>();

            public override string TestType => "StubTest";

            public override string XmlElementName => "test-case";

            public override bool HasChildren => false;

            public override IList<ITest> Tests => Array.Empty<ITest>();

            public override TestResult MakeTestResult() => throw new NotSupportedException();

            public override TNode AddToXml(TNode parentNode, bool recursive) => parentNode.AddElement("test-case");
        }
    }
}
