// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public class SerialLogValidationTests
{
	[Theory]
	[InlineData("contains \"alpha\"", "alpha", true)]
	[InlineData("contains \"alpha\"", "beta", false)]
	[InlineData("not-contains \"alpha\"", "beta", true)]
	[InlineData("not-contains \"alpha\"", "alpha", false)]
	[InlineData("count \"ab\" == 2", "abab", true)]
	[InlineData("count \"ab\" == 2", "ab", false)]
	[InlineData("count \"ab\" >= 2", "ababab", true)]
	[InlineData("count \"ab\" >= 2", "ab", false)]
	[InlineData("regex \"a[0-9]+\"", "a123", true)]
	[InlineData("regex \"a[0-9]+\"", "abc", false)]
	[InlineData("contains \"a,b,c\"", "a,b,c", true)]
	[InlineData("contains \"name=\\\"worker\\\"\"", "name=\"worker\"", true)]
	[InlineData("regex \"a\\d+\"", "a123", true)]
	[InlineData("contains \"\"", "abc", true)]
	[InlineData("not-contains \"\"", "abc", false)]
	[InlineData("regex \"\"", "abc", true)]
	[InlineData("count \"\" == 4", "abc", true)]
	[InlineData("count \"\" >= 5", "abc", false)]
	public void EvaluatesEachKind(string expression, string log, bool expected)
	{
		var validation = SerialLogValidation.Parse($"1, example, {expression}");
		Assert.Equal(expected, validation.Evaluate(log).Count == 0);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" \n\t")]
	[InlineData("1, name")]
	[InlineData("1, , contains \"x\"")]
	[InlineData("1, name, contains \"x\"\n1, other, contains \"y\"")]
	[InlineData("2, name, contains \"x\"\n1, other, contains \"y\"")]
	[InlineData("1, name, unknown \"x\"")]
	[InlineData("1, name, count \"x\" > 1")]
	[InlineData("1, name, regex \"[\"")]
	[InlineData("1, name, contains \"a\" junk \"b\"")]
	public void RejectsMalformedOrEmptyFiles(string checks)
	{
		Assert.Throws<FormatException>(() => SerialLogValidation.Parse(checks));
	}

	[Fact]
	public void MalformedCheckReportsItsSourceLine()
	{
		var exception = Assert.Throws<FormatException>(() => SerialLogValidation.Parse("1, first, contains \"x\"\n\n2, second, unknown \"y\""));
		Assert.Contains("line 3", exception.Message);
	}

	[Fact]
	public void ReportsAllFailedChecksByNumberNameAndExpression()
	{
		var validation = SerialLogValidation.Parse("1, first, contains \"a\"\n\n2, second, count \"b\" == 2\n3, third, not-contains \"c\"");
		var failures = validation.Evaluate("ac");
		Assert.Equal(2, failures.Count);
		Assert.Contains("2 (second)", failures[0]);
		Assert.Contains("count \"b\" == 2", failures[0]);
		Assert.Contains("3 (third)", failures[1]);
	}

	[Fact]
	public void ValidatesSavedLogAndKeepsCaptureErrors()
	{
		var path = Path.GetTempFileName();
		var output = new List<string>();
		var validation = SerialLogValidation.Parse("1, marker, contains \"done\"");

		try
		{
			File.WriteAllText(path, "done");
			Assert.True(validation.ValidateFile(path, output.Add));
			Assert.Equal("done", File.ReadAllText(path));
			Assert.Equal("Validation Result: PASSED", File.ReadAllLines(path + ".validation.txt")[0]);

			output.Clear();
			Assert.False(validation.ValidateFile(path, output.Add, new[] { "Serial capture failed" }));
			Assert.Equal(new[] { "Serial capture failed", "Validation Result: FAILED" }, File.ReadAllLines(path + ".validation.txt"));
			Assert.Contains("Serial capture failed", output);
		}
		finally
		{
			File.Delete(path);
			File.Delete(path + ".validation.txt");
		}
	}
}
