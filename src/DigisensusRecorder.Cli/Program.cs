using DigisensusRecorder.Cli;
using DigisensusRecorder.Core;

QuitSignal.ExitWhenAsked();
StandardStreams.UseUtf8();
return CommandLine.Run(args, StandardStreams.Input(), StandardStreams.Output(), StandardStreams.Error(),
    new AgentSocketClient(AgentSocket.Name, RecorderApp.Open));
