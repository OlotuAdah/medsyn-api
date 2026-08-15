using Core.Common.Constants;
using Core.Common.Extension;
using Core.Middlewares;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => { });

// Add Swagger documentations
builder.Services.AddSwaggerWithJwtAuth(AppConstants.GeolocationServiceDesc);
builder.Services.AddControllers();

WebApplication app = builder.Build();
app.UseSwaggerDocumentation(AppConstants.GeolocationServiceSwaggerDescription, isDevEnv: app.Environment.IsDevelopment());
// Add the global exception handler middleware
app.UseGlobalExceptionHandler(app.Environment.IsDevelopment());
app.UseHttpsRedirection();
app.UseRouting();
// Authentication & Authorization must be after UseRouting and before UseEndpoints/MapControllers
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();
