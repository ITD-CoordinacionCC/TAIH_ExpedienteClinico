# API de Expediente Clínico. Se construye desde la raíz del repositorio (ver docker-compose.yml) con el contexto
# adicional "seguridad" = ../TAIH_Seguridad (librería TAIH.Seguridad.SecurityLibrary, CLAUDE.md 14.4).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src/TAIH_ExpedienteClinico
COPY . .
# La referencia de proyecto es ..\..\TAIH_Seguridad\src\...: queda en /src/TAIH_Seguridad.
COPY --from=seguridad src /src/TAIH_Seguridad/src
# bin/obj copiados desde Windows traen rutas locales: se eliminan antes de restaurar.
RUN find /src -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
# Los paquetes NuGet quedan en caché entre compilaciones.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages dotnet publish TAIH_ExpedienteClinico/TAIH_ExpedienteClinico.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilacion /app .
EXPOSE 5104
ENTRYPOINT ["dotnet", "TAIH_ExpedienteClinico.dll"]
