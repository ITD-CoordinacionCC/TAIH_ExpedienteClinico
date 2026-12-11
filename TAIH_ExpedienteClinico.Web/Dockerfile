# Frontend de Expediente Clínico (Bootstrap estático servido por ASP.NET Core). Construir desde la raíz del repositorio.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src
COPY TAIH_ExpedienteClinico.Web/TAIH_ExpedienteClinico.Web.csproj TAIH_ExpedienteClinico.Web/
RUN dotnet restore TAIH_ExpedienteClinico.Web/TAIH_ExpedienteClinico.Web.csproj
COPY TAIH_ExpedienteClinico.Web/ TAIH_ExpedienteClinico.Web/
RUN dotnet publish TAIH_ExpedienteClinico.Web/TAIH_ExpedienteClinico.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilacion /app .
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5105
ENTRYPOINT ["dotnet", "TAIH_ExpedienteClinico.Web.dll"]
