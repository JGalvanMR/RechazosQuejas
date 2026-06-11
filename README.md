# 📦 Nombre del Módulo: `RechazosQuejas`

> **Tipo:** Aplicación web ASP.NET Web Forms (.NET 4.7.2)  
> **Componentes:** HTTP Handler (`QuejasHandler.ashx`) + Dashboard HTML (`quejas_dashboard.html`)  
> **Propietario declarado:** HP Inc. (AssemblyInfo.cs — Copyright 2026)  
> **Base de datos:** SQL Server · Instancia `192.168.123.6,1433` · Catálogo `GAB_Irapuato`

---

## 🧭 Propósito

`RechazosQuejas` es un módulo de inteligencia operativa que consolida y presenta métricas de cajas rechazadas en el proceso de calidad agrícola. Su función central es ofrecer a los equipos de operaciones y calidad una vista unificada del comportamiento de rechazos: detalle diario, comparativa día-a-día, comparativa semanal y evolución anual por semana. El módulo opera sobre datos ya registrados en el sistema transaccional (`GAB_Irapuato`) y no genera ni modifica registros.

---

## ⚙️ Responsabilidades

- Exponer un endpoint HTTP (`QuejasHandler.ashx`) que ejecuta cuatro consultas SQL analíticas y retorna un objeto JSON consolidado.
- Filtrar datos de rechazo según el parámetro de fecha aplicado: **fecha de registro** (`que_fecha`) o **fecha de embarque** (`que_fechaemb`).
- Calcular comparativos automáticos de: día anterior vs. mismo día de la semana previa, semana actual vs. semana anterior, y año en curso vs. año anterior por número de semana.
- Serializar resultados a JSON sin dependencias externas, mediante un serializador manual.
- Renderizar un dashboard HTML interactivo que consume el handler, presentando tarjetas KPI, tabla paginada/filtrable/ordenable y gráfica de líneas histórica.
- Habilitar CORS de forma irrestricta para permitir consumo desde cualquier origen.

---

## 🔄 Flujo de Funcionamiento

**Backend — `QuejasHandler.ashx`**

1. El cliente realiza una petición `POST` al handler con el parámetro de formulario `embarque` (`0` = fecha registro, cualquier otro valor = fecha embarque).
2. El handler establece cabeceras de respuesta: `Content-Type: application/json`, `Cache-Control: no-store` y `Access-Control-Allow-Origin: *`.
3. Se abre una única conexión `SqlConnection` reutilizada para las cuatro consultas.
4. Se ejecutan secuencialmente: **SqlListado**, **SqlTotalesDia**, **SqlTotalesSemana** y **SqlComparativoSemanas**, cada una retornando un `DataTable`.
5. Cada `DataTable` se serializa a JSON array mediante el método `SerializarTabla`, que itera filas y columnas resolviendo el tipo .NET a su equivalente JSON (`bool`, `int`, `decimal`, `DateTime`, `string`).
6. Los cuatro arrays se ensamblan en un objeto JSON raíz con las claves: `listado`, `totalesDia`, `totalesSemana` y `comparativoSemanas`.
7. En caso de excepción no controlada, se retorna HTTP 500 con un objeto `{"error":true,"mensaje":"..."}`.

**Frontend — `quejas_dashboard.html`**

1. Al cargar el DOM, se inicia un reloj en tiempo real y se llama `cargarDatos()`.
2. `cargarDatos()` hace `POST` al handler con `embarque=0` y espera la respuesta JSON.
3. La respuesta ramifica hacia cinco funciones de render independientes: `renderTotalesDia`, `renderTotalesSemana`, `renderComparativoAnual`, `renderGraficaSemanas` y `renderTabla`.
4. La tabla admite búsqueda en tiempo real sobre todos los campos, ordenamiento por columna (ascendente/descendente) y paginación de 20 registros por página.
5. La gráfica de líneas (Chart.js) muestra año actual vs. año anterior por número de semana, con tooltip compartido en modo `index`.
6. El loader se oculta y el contenido principal se muestra únicamente tras una respuesta exitosa.

---

## 📐 Reglas de Negocio

### 🔒 Restricciones

| # | Regla | Origen |
|---|-------|--------|
| R1 | El listado solo incluye quejas con `que_status IN ('T', 'A')`. | `SqlListado` — cláusula `WHERE` |
| R2 | Los cálculos de totales (día, semana, anual) excluyen quejas con `que_status = 'C'` (canceladas). | `SqlTotalesDia`, `SqlTotalesSemana`, `SqlComparativoSemanas` — `WHERE que_status <> 'C'` |
| R3 | El listado cubre exclusivamente el día anterior (`DATEADD(DAY, -1, GETDATE())`); no se exponen registros del día en curso ni de días previos a ayer. | `SqlListado` — filtro de fecha doble (>= y <=) |
| R4 | La comparativa semanal histórica (`SqlComparativoSemanas`) solo incluye semanas con número de semana `> 0` y restringe el año anterior hasta la semana en curso (`A.que_semana <= DATEPART(WEEK, GETDATE())`), evitando comparar semanas futuras del año anterior. | `SqlComparativoSemanas` — cláusula `WHERE` |
| R5 | El porcentaje de variación diaria devuelve `NULL` cuando el denominador (total del mismo día de la semana anterior) es cero, evitando error de división. | `SqlTotalesDia` — `CASE WHEN ... = 0 THEN NULL` |

### ✅ Validaciones

| # | Validación | Cobertura |
|---|-----------|-----------|
| V1 | Si el handler retorna `{"error":true,...}` el frontend muestra un bloque de error visual y no renderiza ninguna sección. | `cargarDatos()` — bloque `catch` y verificación `data.error` |
| V2 | Si una sección de datos llega vacía o nula (`!arr \|\| !arr.length`), las funciones de render retornan sin lanzar excepción. | `renderTotalesDia`, `renderTotalesSemana`, `renderComparativoAnual` |
| V3 | Valores `null` o `DBNull` se serializan como el literal JSON `null` (no como cadena vacía ni excepción). | `SerializarValor` — verificación `val == DBNull.Value` |
| V4 | Los valores numéricos flotantes y decimales se serializan usando `InvariantCulture`, garantizando punto decimal independientemente del locale del servidor. | `SerializarValor` |
| V5 | El contenido de celdas se escapa con `escHtml()` antes de inyectarse en el DOM, previniendo XSS en el lado cliente. | `actualizarTabla()` — `escHtml()` |

### 🔁 Agrupaciones

| # | Regla | Consulta |
|---|-------|---------|
| A1 | Las cajas rechazadas se agregan (`SUM(B.qud_cantrecha)`) por folio, producto, variedad, proveedor-rancho, problema, cliente, sucursal, transporte, tipo, CEDIS y observación. Un folio puede tener múltiples detalles y se presenta una fila consolidada por cada combinación única. | `SqlListado` — `GROUP BY` |
| A2 | El comparativo histórico agrupa por número de semana (`A.que_semana`) y aplica `SUM` condicional por año, produciendo una fila por semana con dos columnas de totales. | `SqlComparativoSemanas` — `GROUP BY A.que_semana` |

### ⚙️ Reglas Operativas

| # | Regla | Detalle |
|---|-------|---------|
| O1 | El parámetro `embarque` determina el campo de fecha para el listado y la comparativa diaria: `0` → `A.que_fecha` (fecha de registro); cualquier otro valor → `A.que_fechaemb` (fecha de embarque). | `SqlListado`, `SqlTotalesDia` — asignación ternaria de `emb` |
| O2 | La comparativa semanal (`SqlTotalesSemana`) **ignora el parámetro `embarque`**: siempre filtra por `A.que_fecha` y `A.que_semana`, sin usar el campo `emb` calculado. | `SqlTotalesSemana` — bug de implementación detectado |
| O3 | La comparativa diaria considera "mismo día de la semana anterior" como exactamente 8 días atrás (`DATEADD(DAY, -8, GETDATE())`), no el día equivalente por semana ISO. | `SqlTotalesDia` |
| O4 | El número de semana utilizado es el de SQL Server (`DATEPART(WEEK, ...)`), que considera el domingo como inicio de semana, no el estándar ISO 8601 (lunes). Existe código comentado con `ISO_WEEK` que fue descartado. | `SqlTotalesSemana`, `SqlComparativoSemanas` |
| O5 | La paginación del frontend muestra 20 registros por página (`ROWS_PER_PAGE = 20`). El filtro de búsqueda opera sobre los datos ya cargados en memoria (sin petición adicional al servidor). | `quejas_dashboard.html` — constante y lógica cliente |
| O6 | Los badges de tendencia del dashboard usan semántica inversa a lo esperado: el badge rojo (`badge--up`) indica incremento en rechazos (situación negativa para el negocio), y el azul (`badge--down`) indica reducción. | `renderBadge()` — clases CSS asignadas por signo del porcentaje |
| O7 | La rancho/tabla se resuelve mediante subconsulta correlacionada sobre `tb_cat_tablas` con `TOP 1`, retornando el primer registro sin orden definido si existe más de uno. | `SqlListado` — subconsulta `TOP 1 C.tbl_nombre` |

---

## 🔗 Dependencias

| Dependencia | Tipo | Versión | Uso |
|-------------|------|---------|-----|
| .NET Framework | Runtime | 4.7.2 | Plataforma base de ejecución |
| `System.Data.SqlClient` | Librería .NET | Incluida en FW 4.7.2 | Conexión y consulta a SQL Server |
| SQL Server | Motor de base de datos | No especificada | Instancia `192.168.123.6,1433`, catálogo `GAB_Irapuato` |
| `Microsoft.CodeDom.Providers.DotNetCompilerPlatform` | NuGet | 2.0.1 | Compilación Roslyn en tiempo de ejecución |
| Chart.js | Librería JS (CDN) | 4.4.1 | Renderizado de gráfica de líneas histórica |
| Google Fonts (CDN) | Servicio externo | — | Tipografías: DM Mono, Syne, DM Sans |
| Tablas SQL requeridas | Base de datos | — | `tb_mstr_quejas`, `tb_det_quejas`, `tb_cat_problemas`, `tb_cat_areas_queja`, `tb_cat_tablas` |

---

## ⚠️ Riesgos Técnicos

### 🔴 CRÍTICO

**RT-01 — Credenciales hardcodeadas en código fuente**
La cadena de conexión está literalmente embebida en `QuejasHandler.ashx.cs` con usuario `sa`, contraseña en texto plano (`Gabira2026$`) e IP directa del servidor. Cualquier persona con acceso al binario compilado, al repositorio de código o al directorio IIS puede extraer estas credenciales. El usuario `sa` tiene privilegios de administrador total sobre SQL Server.

**RT-02 — Sin autenticación ni autorización en el handler**
`QuejasHandler.ashx` es accesible públicamente sin ningún mecanismo de autenticación. Cualquier cliente que conozca la URL puede obtener todos los datos de rechazo y ejecutar las cuatro consultas SQL.

**RT-03 — CORS irrestricto**
La cabecera `Access-Control-Allow-Origin: *` permite que cualquier sitio web en cualquier origen consuma este handler desde el navegador del usuario, facilitando ataques CSRF y exfiltración de datos desde contextos no autorizados.

### 🟠 ALTO

**RT-04 — División por cero en `SqlTotalesSemana`**
La consulta calcula el porcentaje de variación semanal sin proteger el caso en que el total de la semana anterior sea cero, a diferencia de `SqlTotalesDia` que sí implementa `CASE WHEN ... = 0 THEN NULL`. Si la semana anterior no tiene registros, SQL Server retornará un error de división por cero.

**RT-05 — Error de JavaScript en carga de página**
El código JavaScript referencia `document.getElementById("btnEmbarques")` y adjunta un listener de `click`. Sin embargo, el elemento HTML correspondiente está comentado en el markup. Esto produce una excepción `TypeError: Cannot read properties of null` en consola que, dependiendo del entorno, puede interrumpir la ejecución posterior del script.

**RT-06 — Gráfica de datos reales siempre sobrescrita por datos de ejemplo**
La función anónima autoinvocada `mostrarEjemplo()` al final del script llama a `renderGraficaSemanas(datosEjemplo)` de forma incondicional al cargar la página. Como `cargarDatos()` también llama `renderGraficaSemanas(data.comparativoSemanas)` de forma asíncrona, el resultado final depende del orden de resolución, pero en la mayoría de los casos los datos reales se mostrarán correctamente. No obstante, en condiciones de respuesta rápida del servidor, ambas llamadas pueden ejecutarse casi simultáneamente. Cuando `cargarDatosEmbarque()` es invocado, no llama `renderGraficaSemanas`, por lo que la gráfica siempre muestra datos de ejemplo en ese modo.

**RT-07 — Desincronización del parámetro `embarque` en `SqlTotalesSemana`**
La variable `emb` se calcula correctamente a partir del parámetro recibido, pero el cuerpo de la consulta `SqlTotalesSemana` no la utiliza: todas las referencias de fecha están hardcodeadas como `A.que_fecha`. Esto significa que al solicitar datos por fecha de embarque, las tarjetas KPI semanales siempre mostrarán totales por fecha de registro.

**RT-08 — Descalce de nombre de campo: `causas_rechazo` vs. `causa_rechazo`**
El SQL retorna la columna con alias `causa_rechazo` (singular), pero la definición de columnas del frontend (`COLUMNS`) la referencia como `causas_rechazo` (plural). En consecuencia, esa columna siempre aparece vacía en la tabla del dashboard.

### 🟡 MEDIO

**RT-09 — Serializador JSON manual sin manejo de Unicode avanzado**
`QuoteJson()` escapa `\`, `"`, `\n`, `\r`, `\t`, pero no escapa caracteres de control adicionales (`\u0000`–`\u001F`) ni el carácter `/`. Datos con caracteres de control en observaciones o nombres podrían producir JSON malformado.

**RT-10 — Consulta con `TOP 1` sin `ORDER BY` para resolución de rancho**
La subconsulta que obtiene `tbl_nombre` en `SqlListado` usa `TOP 1` sin cláusula `ORDER BY`, produciendo resultados no determinísticos si un producto tiene múltiples registros en `tb_cat_tablas`.

**RT-11 — Ausencia de timeout de comando SQL**
`SqlCommand` se instancia sin establecer `CommandTimeout`, heredando el valor por defecto de 30 segundos. La cadena de conexión define `Connect Timeout=130` (para establecer conexión), pero las consultas analíticas sobre grandes volúmenes podrían exceder el timeout de comando y fallar silenciosamente.

**RT-12 — Dependencia de disponibilidad de CDN externo**
Chart.js se carga desde `cdnjs.cloudflare.com` y las tipografías desde `fonts.googleapis.com`. En entornos de red industrial restringida o ante una interrupción del CDN, el dashboard no renderizará la gráfica ni aplicará las fuentes correctas.

---

## 🧪 Casos Edge

**CE-01 — Primera semana del año (`que_semana = 0` o semana 1 sin datos previos)**
Si `DATEPART(WEEK, GETDATE()) - 1 = 0` (primera semana del año), `SqlTotalesSemana` intentará buscar registros de la semana 0, que generalmente no existen. El resultado sería totales de semana anterior en cero, y la división en `porcentaje_diferencia` lanzaría error (ver RT-04).

**CE-02 — Ejecución en domingo**
`DATEPART(WEEK, ...)` con inicio de semana en domingo puede producir que "ayer" (sábado) pertenezca a una semana distinta a la del "día actual". Los totales de "semana actual" podrían no incluir el registro del sábado en función del cutoff temporal.

**CE-03 — Sin registros del día anterior**
Si no hubo actividad el día anterior, `SqlListado` retorna un array vacío. El frontend renderiza "Sin registros para mostrar" y el banner indica "0 registros". Los KPIs de `totalesDia` mostrarían `0` en ambas columnas y `porcentaje_diferencia = NULL`, lo que el frontend traduce a badge "N/D".

**CE-04 — Observaciones con caracteres especiales**
Campos como `que_observacion` pueden contener saltos de línea, comillas o caracteres extendidos del español. El serializador manual escapa `\n` y `\r`, pero no garantiza correctitud ante caracteres Unicode fuera del BMP o caracteres de control ASCII (ver RT-09).

**CE-05 — Múltiples instancias del mismo `que_folio` con diferente problema**
El `GROUP BY` de `SqlListado` incluye `B.qud_problema`, por lo que un folio con varios problemas distintos generará múltiples filas. El usuario verá el mismo folio repetido, lo que puede interpretarse incorrectamente como duplicados.

---

## 🧱 Suposiciones Detectadas

**SA-01** El sistema asume que la columna `que_semana` en `tb_mstr_quejas` está precalculada y es confiable; no recalcula el número de semana desde la fecha.

**SA-02** Se asume que `que_status` solo puede tomar los valores `'T'`, `'A'` y `'C'`. No existe documentación de otros estados posibles en el código.

**SA-03** Se asume que el servidor IIS donde se despliega el handler tiene acceso de red directo (sin firewall intermedio) a `192.168.123.6` puerto `1433`.

**SA-04** El dashboard asume que el JSON del handler siempre incluye las claves `listado`, `totalesDia`, `totalesSemana` y `comparativoSemanas`. Si el handler evoluciona y renombra claves, el frontend fallará silenciosamente.

**SA-05** Se asume que `tb_mstr_quejas.que_folio` es el identificador único de queja y que `tb_det_quejas` tiene relación uno-a-muchos sobre este campo.

**SA-06** El cálculo de "ayer" en el banner del dashboard se realiza en el cliente (`new Date()` en JavaScript), asumiendo que el reloj del navegador del usuario está sincronizado y en la misma zona horaria que el servidor SQL.

---

## 📈 Recomendaciones Técnicas

**REC-01 — [CRÍTICO] Migrar credenciales a `Web.config` con cifrado DPAPI**
Eliminar inmediatamente la cadena de conexión del código fuente. Moverla a la sección `<connectionStrings>` de `Web.config` y aplicar cifrado con `aspnet_regiis -pe`. Adicionalmente, reemplazar el usuario `sa` por una cuenta de servicio con permisos mínimos (`SELECT` sobre las tablas requeridas).

```xml
<!-- Web.config -->
<connectionStrings>
  <add name="GabIrapuato"
       connectionString="Data Source=192.168.123.6,1433;Initial Catalog=GAB_Irapuato;
                         User ID=app_quejas;Password=***;MultipleActiveResultSets=True"
       providerName="System.Data.SqlClient" />
</connectionStrings>
```

**REC-02 — [CRÍTICO] Implementar autenticación en el handler**
Agregar validación de sesión o token (mínimo Windows Authentication dado el contexto corporativo) antes de ejecutar cualquier consulta. Alternativamente, restringir el handler a peticiones desde la misma red interna mediante filtro IP en IIS o un `HttpModule`.

**REC-03 — [ALTO] Corregir RT-04: proteger división en `SqlTotalesSemana`**
Aplicar el mismo patrón `CASE WHEN denominador = 0 THEN NULL ELSE ROUND(...) END` ya utilizado en `SqlTotalesDia`.

**REC-04 — [ALTO] Corregir RT-05: remover o restaurar el listener de `btnEmbarques`**
Si el botón de embarque está deshabilitado intencionalmente, eliminar el bloque `document.getElementById("btnEmbarques").addEventListener(...)`. Si está en desarrollo, descomentar el elemento HTML correspondiente.

**REC-05 — [ALTO] Corregir RT-06: eliminar el IIFE `mostrarEjemplo()`**
Remover completamente la función `mostrarEjemplo()` del código de producción. La gráfica debe poblarse únicamente desde `data.comparativoSemanas` dentro de `cargarDatos()`. Si se requiere modo demo, manejarlo mediante un flag de entorno.

**REC-06 — [ALTO] Corregir RT-07: usar el campo `emb` en `SqlTotalesSemana`**
Modificar la consulta para que use `{emb}` en los filtros de fecha, de forma coherente con el comportamiento de `SqlListado` y `SqlTotalesDia`. Adicionalmente, añadir `renderGraficaSemanas` a `cargarDatosEmbarque()`.

**REC-07 — [ALTO] Corregir RT-08: unificar alias de columna**
Cambiar el alias SQL de `causa_rechazo` a `causas_rechazo` (o viceversa en el array `COLUMNS` del frontend) para que la columna se muestre correctamente en la tabla.

**REC-08 — [MEDIO] Reemplazar el serializador manual por `Newtonsoft.Json` o `System.Text.Json`**
El serializado manual es frágil y difícil de mantener. Agregar el paquete NuGet `Newtonsoft.Json` y serializar los `DataTable` con `JsonConvert.SerializeObject`, garantizando correctitud de encoding para todos los tipos y caracteres.

**REC-09 — [MEDIO] Añadir `ORDER BY` a la subconsulta de rancho**
Definir un criterio de ordenamiento explícito en la subconsulta `TOP 1 C.tbl_nombre` (por ejemplo, por clave) para garantizar resultados determinísticos.

**REC-10 — [MEDIO] Alojar Chart.js y las fuentes de forma local**
Descargar Chart.js 4.4.1 y las fuentes web al proyecto para eliminar la dependencia de CDN externo, especialmente crítico en entornos industriales con acceso a internet restringido.

**REC-11 — [BAJO] Consolidar CORS a orígenes específicos**
Reemplazar `Access-Control-Allow-Origin: *` por el dominio o IP específica del dashboard, o eliminar la cabecera si el dashboard y el handler residen en el mismo origen.

---

## 🧾 Resumen Ejecutivo

El módulo `RechazosQuejas` es una herramienta de monitoreo de calidad que permite a los equipos operativos conocer, en tiempo casi real, cuántas cajas de producto fueron rechazadas el día anterior, cómo ese número se compara con la misma semana previa, y cómo evoluciona la tendencia a lo largo del año. La información se presenta en un panel visual accesible desde cualquier navegador, sin necesidad de acceder directamente al sistema de base de datos.

El módulo funciona correctamente para su propósito principal de consulta de datos, pero presenta **cuatro defectos de comportamiento activos** que afectan la exactitud de la información presentada: la columna "Causa" de la tabla siempre aparece vacía, la comparativa semanal ignora el filtro por fecha de embarque, la gráfica histórica en modo embarque no se actualiza, y existe riesgo de error de servidor al inicio de año. Adicionalmente, el sistema tiene **vulnerabilidades de seguridad críticas** relacionadas con la exposición de credenciales de base de datos y la ausencia de control de acceso, que deben ser atendidas antes de cualquier despliegue en entornos accesibles desde fuera de la red interna de la empresa.

La corrección de los defectos de comportamiento tiene un esfuerzo estimado bajo (cambios quirúrgicos en SQL y JavaScript), mientras que la remediación de seguridad requiere coordinación con el área de infraestructura para gestión de credenciales y política de acceso.
