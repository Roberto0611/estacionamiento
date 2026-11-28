var builder = WebApplication.CreateBuilder(args);
// La contraseña de la base va en appsettings.Local.json (no se sube al repo; copia appsettings.Local.ejemplo.json)
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// El dashboard se sirve directo desde la carpeta de diseño: http://localhost:5195/ abre la v3.
var diseno = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "dashboard", "diseno"));
if (Directory.Exists(diseno))
{
    var archivos = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(diseno);
    var inicio = new DefaultFilesOptions { FileProvider = archivos };
    inicio.DefaultFileNames.Clear();
    inicio.DefaultFileNames.Add("dashboard-v3.html");
    app.UseDefaultFiles(inicio);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = archivos,
        // Que el navegador siempre pregunte si hay versión nueva (si no cambió, responde "igual" y no la vuelve a bajar)
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
    });
}

app.UseAuthorization();

app.MapControllers();

app.Run();

