var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithPgAdmin();

var db = postgres.AddDatabase("db", "apidb");

var redis = builder.AddRedis("redis")
    .WithRedisCommander();

builder.AddProject<Projects.Api>("api")
    .WithReference(db)
    .WithReference(redis);

builder.Build().Run();
