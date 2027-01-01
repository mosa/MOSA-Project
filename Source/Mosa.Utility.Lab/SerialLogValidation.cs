// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Copied from Mosa.Utility.Launcher/SerialLogValidation.cs (spec 21.1: copy in, don't call into).

using System.Globalization;
using System.Text.RegularExpressions;

namespace Mosa.Utility.Lab;

public sealed class SerialLogValidation
{
	private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
	private readonly List<Check> checks;

	private SerialLogValidation(List<Check> checks) => this.checks = checks;

	public static SerialLogValidation Parse(string contents)
	{
		ArgumentNullException.ThrowIfNull(contents);
		var checks = new List<Check>();
		var previous = -1;
		using var reader = new StringReader(contents);
		string line;
		var lineNumber = 0;

		while ((line = reader.ReadLine()) != null)
		{
			lineNumber++;
			if (string.IsNullOrWhiteSpace(line))
				continue;

			var fields = line.Split(',', 3);

			if (fields.Length != 3 || !int.TryParse(fields[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= previous ||
				string.IsNullOrWhiteSpace(fields[1]) || string.IsNullOrWhiteSpace(fields[2]))
				throw new FormatException($"Checks file line {lineNumber}: expected an increasing number, name, and expression.");

			var name = fields[1].Trim();
			var expression = fields[2].Trim();
			Match match;
			try
			{
				match = Regex.Match(expression, "^(contains|not-contains|count|regex)\\s+\"((?:\\\\.|[^\"\\\\])*)\"(?:\\s*(==|>=)\\s*([0-9]+))?$", RegexOptions.CultureInvariant, RegexTimeout);
			}
			catch (RegexMatchTimeoutException exception)
			{
				throw new FormatException($"Checks file line {lineNumber}: check expression is too complex.", exception);
			}

			if (!match.Success || (match.Groups[1].Value == "count") != match.Groups[3].Success)
				throw new FormatException($"Checks file line {lineNumber}: invalid or unrecognized check '{expression}'.");

			var text = match.Groups[2].Value.Replace("\\\"", "\"");
			var count = 0;

			if (match.Groups[3].Success && !int.TryParse(match.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out count))
				throw new FormatException($"Checks file line {lineNumber}: count is out of range.");

			Regex regex = null;
			if (match.Groups[1].Value == "regex")
			{
				try
				{
					regex = new Regex(text, RegexOptions.CultureInvariant, RegexTimeout);
				}
				catch (ArgumentException exception)
				{
					throw new FormatException($"Checks file line {lineNumber}: invalid regex: {exception.Message}", exception);
				}
			}

			checks.Add(new Check(number, name, expression, match.Groups[1].Value, text, match.Groups[3].Value, count, regex));
			previous = number;
		}

		if (checks.Count == 0)
			throw new FormatException("Checks file contains no checks.");
		return new SerialLogValidation(checks);
	}

	public IReadOnlyList<string> Evaluate(string log)
	{
		ArgumentNullException.ThrowIfNull(log);
		var failures = new List<string>();

		foreach (var check in checks)
		{
			try
			{
				var matches = check.Kind switch
				{
					"contains" => log.Contains(check.Text, StringComparison.Ordinal),
					"not-contains" => !log.Contains(check.Text, StringComparison.Ordinal),
					"regex" => check.Regex.IsMatch(log),
					"count" => CompareCount(log, check),
					_ => false
				};
				if (!matches)
					failures.Add($"Check {check.Number} ({check.Name}) failed: {check.Expression}");
			}
			catch (RegexMatchTimeoutException)
			{
				failures.Add($"Check {check.Number} ({check.Name}) failed: {check.Expression} (regex timed out)");
			}
		}

		return failures;
	}

	public bool ValidateFile(string logPath, Action<string> output, IEnumerable<string> errors = null)
	{
		ArgumentNullException.ThrowIfNull(output);
		var failures = errors == null ? new List<string>() : new List<string>(errors);
		var report = new System.Text.StringBuilder();

		failures.AddRange(Evaluate(File.ReadAllText(logPath)));

		foreach (var failure in failures)
		{
			output(failure);
			report.AppendLine(failure);
		}

		var result = failures.Count == 0 ? "Validation Result: PASSED" : "Validation Result: FAILED";

		output(result);
		report.AppendLine(result);

		var reportPath = logPath + ".validation.txt";

		File.WriteAllText(reportPath, report.ToString());
		output($"Validation report: {reportPath}");

		return failures.Count == 0;
	}

	private static bool CompareCount(string log, Check check)
	{
		if (check.Text.Length == 0)
		{
			// An empty string occurs at every character boundary.
			var occurrences = (long)log.Length + 1;

			return check.Comparison == "==" ? occurrences == check.Count : occurrences >= check.Count;
		}

		var count = 0;
		var offset = 0;

		while ((offset = log.IndexOf(check.Text, offset, StringComparison.Ordinal)) >= 0)
		{
			count++;
			offset += check.Text.Length;
		}

		return check.Comparison == "==" ? count == check.Count : count >= check.Count;
	}

	private sealed record Check(int Number, string Name, string Expression, string Kind, string Text, string Comparison, int Count, Regex Regex);
}
