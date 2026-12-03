using Entwine.Relay;

// Its settings come from the environment (see docs/RELAY.md); RelayApp itself reads none, so the tests start it clean.
RelayApp.Build(args, dataFile: Environment.GetEnvironmentVariable("ENTWINE_DATA"), trustProxy: Environment.GetEnvironmentVariable("ENTWINE_TRUST_PROXY")).Run();
