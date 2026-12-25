# 💰 Plan Maestro de Desarrollo: Módulo 4 - Motor de Valoración Masiva (Avalúos)
## Sistema de Gestión Catastral (SGC) - GAD Municipal de Antonio Ante

---

> [!IMPORTANT]
> **Documento Oficial de Arquitectura y Hoja de Ruta de Desarrollo**  
> Este documento establece la planificación técnica para el núcleo financiero del sistema. El objetivo es implementar un motor de cálculo auditable, inmutable por Año Fiscal, y que soporte la simulación de avalúos antes de la emisión del "Hecho Generador" hacia el módulo de Rentas.

---

## 📑 Tabla de Contenidos
1. [Desglose Detallado de Pasos (Sprints)](#1-desglose-detallado-de-pasos-sprints)
2. [Flujo Arquitectónico de Valoración (CQRS)](#2-flujo-arquitectónico-de-valoración-cqrs)
3. [Prompts Maestros para los Equipos de Desarrollo](#3-prompts-maestros-para-los-equipos-de-desarrollo)

---

## 🔬 1. Desglose Detallado de Pasos (Sprints)

Aplicaremos *Vertical Slicing*, asegurando que cada paso termine con una funcionalidad probada y un commit limpio.

| Fase / Sprint | Capas Involucradas | Descripción / Tareas Principales | Hito Git (Commit) |
| :--- | :--- | :--- | :--- |
| **Paso 1: Diseño del Dominio Financiero** | Domain, Infrastructure | Creación de entidades paramétricas (`PrecioBaseSuelo`, `CostoReposicion`, `FactorDepreciacion`, `FactorAfectacion`) y transaccional (`LiquidacionPredial`). Configuración Fluent API y Migración. | `feat(avaluos): diseno de dominio y bd para parametros financieros` |
| **Paso 2: CRUD de Parámetros** | Application, API, Client | Endpoints y pantallas Blazor para que el Administrador registre las tablas de precios, costos y factores de depreciación por `AnioFiscal`. | `feat(avaluos): ui y api para administracion de parametros fiscales` |
| **Paso 3: El Motor Matemático (Simulador)** | Application (MediatR), API | Creación del `SimularAvaluoQuery`. Lógica pesada que cruza áreas del Módulo 2 con los parámetros del Paso 1 para calcular el avalúo exacto (Suelo + Construcción depreciada). | `feat(avaluos): motor matematico de simulacion de avaluos en backend` |
| **Paso 4: UI Ficha de Valoración** | Client (Blazor) | Integración de la "Pestaña 4: Valoración Económica" en `FichaCatastralDetalle.razor`. Tarjetas visuales de desglose (Suelo, Bloques, Total) y botón "Simular". | `feat(avaluos): interfaz de simulacion y desglose financiero en ficha` |
| **Paso 5: Emisión del Hecho Generador** | Application, API, Client | Comando `EmitirLiquidacionCommand`. Al presionar "Emitir", guarda el cálculo en BD de forma inmutable, bloquea la edición del predio en ese año fiscal y notifica a Rentas. | `feat(avaluos): emision inmutable del hecho generador a rentas` |

---

## ⚙️ 2. Flujo Arquitectónico de Valoración (CQRS)

```mermaid
sequenceDiagram
    autonumber
    actor Tecnico as Técnico Catastral (Blazor)
    participant API as PrediosController
    participant MediatR as SimularAvaluoQueryHandler
    participant DB_Catastro as Esquema Catastro
    participant DB_Avaluos as Esquema Avaluos

    Tecnico->>API: GET /api/v1/avaluos/simular/{predioId}/{anioFiscal}
    API->>MediatR: Dispatch(SimularAvaluoQuery)
    
    rect rgb(30, 40, 50)
    Note right of MediatR: Fase 1: Extracción de Datos Físicos
    MediatR->>DB_Catastro: Obtener Predio, Dominios y Bloques
    DB_Catastro-->>MediatR: Datos Físicos
    end

    rect rgb(40, 50, 60)
    Note right of MediatR: Fase 2: Carga de Parámetros Económicos
    MediatR->>DB_Avaluos: Obtener Precios Base, Depreciaciones (Año)
    DB_Avaluos-->>MediatR: Parámetros del Año Fiscal
    end

    rect rgb(50, 60, 70)
    Note right of MediatR: Fase 3: Motor Matemático
    MediatR->>MediatR: Calc Terreno = Area * PrecioBase * Afectaciones
    MediatR->>MediatR: Calc Bloques = Sum(Area * CostoBase * Depreciacion)
    end

    MediatR-->>API: AvaluoSimuladoDto (Desglose Completo)
    API-->>Tecnico: Mostrar Tarjetas (Cards) en UI