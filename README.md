
# SGC Antonio Ante

Sistema de Gestión Catastral desarrollado para el
GAD Municipal de Antonio Ante, como parte del proyecto
de titulación de Ingeniería en Software de la
Universidad Técnica del Norte.

## Descripción

El sistema tiene como objetivo facilitar la gestión de
información catastral, la administración de predios,
la visualización geoespacial y los procesos de avalúos,
mediante una arquitectura web modular.

## Módulos

- M1: Seguridad y administración del sistema.
- M2: Gestión catastral.
- M3: Visor geográfico y servicios geoespaciales.
- M4: Avalúos y valoración predial.

## Tecnologías

- .NET 8
- ASP.NET Core Web API
- Blazor WebAssembly
- Entity Framework Core
- Microsoft SQL Server
- ASP.NET Core Identity y JWT
- ArcGIS
- Clean Architecture
- CQRS y MediatR

## Estructura del repositorio

```text
SGC.AntonioAnte/
├── docs/
│   ├── M1_Seguridad/
│   ├── M2_Catastro/
│   ├── M3_VisorGIS/
│   └── M4_Avaluos/
├── src/
│   ├── SGC.AntonioAnte.API/
│   ├── SGC.AntonioAnte.Application/
│   ├── SGC.AntonioAnte.Client/
│   ├── SGC.AntonioAnte.Domain/
│   ├── SGC.AntonioAnte.Infrastructure/
│   └── SGC.AntonioAnte.Shared/
├── .gitignore
├── README.md
└── SGC.AntonioAnte.slnx
```

## Documentación

- [Plan maestro](docs/1_Plan_Maestro.md)
- [Estándares de Git y código](docs/3_Estandares_Git_y_Codigo.md)
- [Manual de referencia técnica](docs/Manual_Referencia_Tecnica_SGC.md)
- [Módulo de seguridad](docs/M1_Seguridad/)
- [Módulo catastral](docs/M2_Catastro/)
- [Módulo de visor GIS](docs/M3_VisorGIS/)
- [Módulo de avalúos](docs/M4_Avaluos/)

## Estado del proyecto

Actualmente en desarrollo, revisión técnica y validación
funcional de sus módulos.

## Autor

Marco Maldonado

Ingeniería en Software
Universidad Técnica del Norte
