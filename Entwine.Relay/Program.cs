using Entwine.Relay;

RelayApp.Build(args, dataFile: Environment.GetEnvironmentVariable("ENTWINE_DATA"), trustProxy: Environment.GetEnvironmentVariable("ENTWINE_TRUST_PROXY")).Run();
