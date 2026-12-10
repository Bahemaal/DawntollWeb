using Dawntoll.Signal;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 65536);
builder.Services.AddSingleton<RoomDirectory>();
var app = builder.Build();
app.MapHub<CrewHub>("/signal");
app.Run();
