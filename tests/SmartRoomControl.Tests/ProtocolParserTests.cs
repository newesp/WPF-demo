using SmartRoomControl.Shared.Protocol;

namespace SmartRoomControl.Tests;

public sealed class ProtocolParserTests
{
    [Fact]
    public void Parse_OkWithKeyValues_ExtractsFields()
    {
        var frame = AvProtocol.Parse("OK PWR=ON TEMP=45C\r\n");

        Assert.Equal(AvFrameKind.Ok, frame.Kind);
        Assert.Equal("ON", frame.GetField("PWR"));
        Assert.True(AvProtocol.TryParseTemperature(frame, out var celsius));
        Assert.Equal(45, celsius);
    }

    [Fact]
    public void Parse_EvtWithOverheatFlag_ExtractsTempAndFlag()
    {
        var frame = AvProtocol.Parse("EVT TEMP=80C OVERHEAT");

        Assert.Equal(AvFrameKind.Evt, frame.Kind);
        Assert.True(frame.HasFlag("OVERHEAT"));
        Assert.True(AvProtocol.TryParseTemperature(frame, out var celsius));
        Assert.Equal(80, celsius);
        Assert.True(celsius >= AvProtocol.OverheatThresholdC);
    }

    [Fact]
    public void Parse_ErrFrame_ExtractsReason()
    {
        var frame = AvProtocol.Parse("ERR INVALID_RANGE");

        Assert.Equal(AvFrameKind.Err, frame.Kind);
        Assert.Equal("INVALID_RANGE", frame.ErrorReason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("GARBAGE DATA")]
    public void Parse_MalformedOrEmpty_ReturnsUnknown(string? line)
    {
        var frame = AvProtocol.Parse(line);
        Assert.Equal(AvFrameKind.Unknown, frame.Kind);
    }
}
