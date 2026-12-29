// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class HomeAndRecordTests
{
	[Theory]
	[InlineData("18-03-73-4b-8e-1f", true)]
	[InlineData("18-03-73-4b-8e-1f-optiplex-790", true)]
	[InlineData("52-54-00-aa-10-01-qemu-1", true)]
	[InlineData("pxe", false)]
	[InlineData("18-03-73-4b-8e-1", false)]
	[InlineData("zz-03-73-4b-8e-1f-x", false)]
	public void MacPrefixRule(string folderName, bool expected)
	{
		Assert.Equal(expected, MacAddress.HasMacPrefix(folderName));
	}

	[Fact]
	public void InstanceIdShape()
	{
		var id = InstanceRecord.NewInstanceId();
		Assert.Equal(7, id.Length);
		Assert.Equal('-', id[3]);
	}

	[Fact]
	public void InstanceRecordRoundTrips()
	{
		var record = new InstanceRecord
		{
			InstanceId = "K7Q-3XD",
			Port = 4100,
			LabPid = 1234,
			LabStarted = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.FromHours(-8)),
		};

		record.Children.Add(new InstanceRecord.ChildEntry("optiplex-790", 4321, record.LabStarted, "/tmp/qmp.sock", null));

		Assert.True(InstanceRecord.TryParse(record.ToText(), out var parsed, out _));
		Assert.Equal("K7Q-3XD", parsed.InstanceId);
		Assert.Equal(4100, parsed.Port);
		Assert.Equal(1234, parsed.LabPid);
		Assert.Single(parsed.Children);
		Assert.Equal("optiplex-790", parsed.Children[0].Device);
	}

	[Fact]
	public void LabConfigDefaults()
	{
		var config = LabConfig.FromValues(new Dictionary<string, string>());
		Assert.Equal(1, config.KeepRuns);
		Assert.Equal(30, config.LeaseInactivityMinutes);
	}
}
