// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// Lab-level configuration, persisted in <home>/lab.txt (spec 5/15).
// Unknown keys are kept and re-emitted; a value that does not parse
// falls back to its default rather than failing the lab.
public sealed class LabConfig
{
	public const int DefaultKeepRuns = 1;
	public const int DefaultLeaseInactivityMinutes = 30;

	private readonly Dictionary<string, string> extra = new Dictionary<string, string>(StringComparer.Ordinal);

	public int KeepRuns { get; set; } = DefaultKeepRuns;

	public int LeaseInactivityMinutes { get; set; } = DefaultLeaseInactivityMinutes;

	public static LabConfig FromValues(Dictionary<string, string> values)
	{
		var config = new LabConfig();

		foreach (var pair in values)
		{
			switch (pair.Key)
			{
				case "keep-runs" when int.TryParse(pair.Value, out var keepRuns) && keepRuns >= 0:
					config.KeepRuns = keepRuns;
					break;

				case "lease-inactivity-minutes" when int.TryParse(pair.Value, out var minutes) && minutes > 0:
					config.LeaseInactivityMinutes = minutes;
					break;

				default:
					config.extra[pair.Key] = pair.Value;
					break;
			}
		}

		return config;
	}

	public IEnumerable<KeyValuePair<string, string>> ToValues()
	{
		yield return new KeyValuePair<string, string>("keep-runs", KeepRuns.ToString());
		yield return new KeyValuePair<string, string>("lease-inactivity-minutes", LeaseInactivityMinutes.ToString());

		foreach (var pair in extra)
			yield return pair;
	}
}
