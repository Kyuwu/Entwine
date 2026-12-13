using Entwine.Relay;

RelayApp.Build(
    args,
    dataFile: Environment.GetEnvironmentVariable("ENTWINE_DATA"),
    trustProxy: Environment.GetEnvironmentVariable("ENTWINE_TRUST_PROXY"),
    insightsPort: int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_INSIGHTS_PORT"), out var port) && port is > 0 and < 65536 ? port : 0).Run();
