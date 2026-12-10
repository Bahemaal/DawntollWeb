using Dawntoll.Signal;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 65536);
builder.Services.AddSingleton<RoomDirectory>();
var resources = new ResourcePack(builder.Configuration["resources"]);
builder.Services.AddSingleton(resources);
builder.Services.AddCors();
var app = builder.Build();
app.UseCors();
app.MapHub<CrewHub>("/signal");
if (resources.Available)
{
    var files = app.MapGroup("/resources").RequireCors(policy => policy.AllowAnyOrigin().WithMethods("GET", "HEAD"));
    files.MapGet("/catalog.json", () => resources.Files.ToArray());
    files.MapGet("/{slot}/{name}", (string slot, string name) => resources.Serve(slot, name));
}
app.Run();
