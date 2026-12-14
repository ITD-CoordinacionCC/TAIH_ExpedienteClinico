# API de Expediente Clínico. Se construye desde la raíz del repositorio (ver docker-compose.yml). La librería de
# Seguridad (CLAUDE.md 14.4) viene en el submódulo externos/TAIH_Seguridad y se copia con el resto.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src/TAIH_ExpedienteClinico
COPY . .
RUN test -f externos/TAIH_Seguridad/src/TAIH.Seguridad.SecurityLibrary/TAIH.Seguridad.SecurityLibrary.csproj || \
    (echo "Falta el submódulo de Seguridad: git submodule update --init" && exit 1)
# bin/obj copiados desde Windows traen rutas locales: se eliminan antes de restaurar.
RUN find /src -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
# Los paquetes NuGet quedan en caché entre compilaciones.
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages dotnet publish TAIH_ExpedienteClinico/TAIH_ExpedienteClinico.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilacion /app .
EXPOSE 5104
ENTRYPOINT ["dotnet", "TAIH_ExpedienteClinico.dll"]
