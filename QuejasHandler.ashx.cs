using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Web;

namespace RechazosQuejas
{
    /// <summary>
    /// Descripción breve de QuejasHandler
    /// </summary>
    public class QuejasHandler : IHttpHandler
    {
        // ─── Cadena de conexión ────────────────────────────────────────────────────
        // Ajusta Server, Database, User y Password según tu entorno.
        private readonly string _connectionString =
            "Data Source= 192.168.123.6,1433;Initial Catalog=GAB_Irapuato;Connect Timeout=130;User ID=sa; Password = Gabira2026$; MultipleActiveResultSets=True";
        //"Server=TU_SERVIDOR;Database=TU_BASE_DE_DATOS;User Id=TU_USUARIO;Password=TU_PASSWORD;";

        public void ProcessRequest(HttpContext context)
        {
            // Cabeceras de respuesta
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Cache.SetNoStore();
            string embarque = context.Request["embarque"];

            // Habilitar CORS si se consume desde otro origen (ajusta según tu entorno)
            context.Response.AddHeader("Access-Control-Allow-Origin", "*");

            try
            {
                string json = ObtenerDatosJson(embarque);
                context.Response.Write(json);
            }
            catch (Exception ex)
            {
                // Devolver error estructurado en JSON
                context.Response.StatusCode = 500;
                context.Response.Write(
                    "{\"error\":true,\"mensaje\":" + QuoteJson(ex.Message) + "}"
                );
            }
        }

        // ─── Método principal: ejecuta todas las consultas y arma el JSON ──────────
        private string ObtenerDatosJson(string embarque)
        {
            using (SqlConnection conn = new SqlConnection(_connectionString))
            {
                conn.Open();

                // 1. Listado del día anterior
                DataTable dtListado = EjecutarConsulta(conn, SqlListado(embarque));

                // 2. Totales por día (hoy anterior vs mismo día semana pasada)
                DataTable dtTotalesDia = EjecutarConsulta(conn, SqlTotalesDia(embarque));

                // 3. Totales por semana (semana actual vs semana anterior)
                DataTable dtTotalesSemana = EjecutarConsulta(conn, SqlTotalesSemana(embarque));

                // 4. Comparativo anual por semana
                DataTable dtComparativoSemanas = EjecutarConsulta(conn, SqlComparativoSemanas());
                // DataTable dtComparativoAnual = EjecutarConsulta(conn, SqlComparativoAnual());

                // Serializar cada sección manualmente (sin dependencias externas)
                StringBuilder sb = new StringBuilder();
                sb.Append("{");

                sb.Append("\"listado\":");
                sb.Append(SerializarTabla(dtListado));
                sb.Append(",");

                sb.Append("\"totalesDia\":");
                sb.Append(SerializarTabla(dtTotalesDia));
                sb.Append(",");

                sb.Append("\"totalesSemana\":");
                sb.Append(SerializarTabla(dtTotalesSemana));
                sb.Append(",");

                sb.Append("\"comparativoSemanas\":");
                sb.Append(SerializarTabla(dtComparativoSemanas));

                //sb.Append("\"comparativoAnual\":");
                //sb.Append(SerializarTabla(dtComparativoAnual));

                sb.Append("}");
                return sb.ToString();
            }
        }

        // ─── SQL: Listado del día anterior ────────────────────────────────────────
        private string SqlListado(string embarque)
        {
            string emb = (embarque == "0") ? "A.que_fecha" : "A.que_fechaemb";

            return $@"
                SELECT 
                  A.que_folio AS folio_queja, 
                  B.nom_producto AS producto, 
                  SUM(B.qud_cantrecha) AS cajas_rechazadas, 
                  (
                    SELECT 
                      D.pro_nombre 
                    FROM 
                      tb_cat_problemas D 
                    WHERE 
                      B.qud_problema = D.pro_clave
                  ) AS causa_rechazo, 
                  A.que_observacion AS observacion_rechazo, 
                  D.area_nombre AS area, 
                  (
                    SELECT 
                      TOP 1 C.tbl_nombre 
                    FROM 
                      tb_cat_tablas C 
                    WHERE 
                      B.prov_clave = C.prov_clave 
                      AND B.rch_clave = C.rch_clave 
                      AND B.tbl_clave = C.tbl_clave
                  ) AS rancho, 
                  B.qud_variedad variedad_producto, 
                  A.que_cliente AS cliente, 
                  A.que_sucursal AS sucursal, 
                  A.que_transporte AS transporte, 
                  C.pro_nombre AS problema, 
                  A.que_pedido AS pedido, 
                  A.que_tipo as tipo, 
                  A.cedis AS cedis_vendedor 
                FROM 
                  tb_mstr_quejas A 
                  JOIN tb_det_quejas B ON A.que_folio = B.que_folio 
                  JOIN tb_cat_areas_queja D ON A.area_queja = D.id_area 
                  INNER JOIN tb_cat_problemas C ON C.pro_clave = B.qud_problema
                WHERE 
                  A.que_status in ('T', 'A') 
                  AND CAST({emb} AS DATE) >= CAST(DATEADD(DAY, -1, GETDATE()) AS DATE) 
                  AND CAST({emb} AS DATE) <= CAST(DATEADD(DAY, -1, GETDATE()) AS DATE) 
                GROUP BY 
                  A.que_folio, 
                  B.nom_producto, 
                  B.prov_clave, 
                  B.rch_clave, 
                  B.tbl_clave, 
                  B.qud_variedad, 
                  A.que_cliente, 
                  A.que_sucursal, 
                  A.que_transporte,
                  B.qud_problema,
                  C.pro_nombre,
                  A.que_pedido, 
                  A.que_tipo, 
                  A.cedis, 
                  A.que_observacion, 
                  D.area_nombre 
                ORDER BY 
                  A.que_folio
                ";
        }
        //private string SqlListado()
        //{
        //    return @"
        //    SELECT
        //        folio_queja,
        //        producto,
        //        cajas_rechazadas,
        //        causas_rechazo,
        //        observacion_rechazo,
        //        area,
        //        rancho,
        //        variedad_producto,
        //        cliente,
        //        sucursal,
        //        transporte,
        //        problema,
        //        pedido,
        //        tipo,
        //        cedis_vendedor
        //    FROM dbo.quejas_calidad   -- <-- Cambia al nombre real de tu tabla/vista
        //    WHERE CAST(fecha_registro AS DATE)
        //          = CAST(DATEADD(DAY, -1, GETDATE()) AS DATE)
        //    ORDER BY folio_queja;
        //";
        //}

        // ─── SQL: Totales por día ─────────────────────────────────────────────────
        // Devuelve: total_dia_actual, total_dia_semana_anterior,
        //           diferencia, porcentaje_diferencia
        private string SqlTotalesDia(string embarque)
        {
            string emb = (embarque == "0") ? "A.que_fecha" : "A.que_fechaemb";

            return $@"
            SELECT
                -- Total del día anterior
                SUM(CASE
                    WHEN CAST({emb} AS DATE)
                         = CAST(DATEADD(DAY, -1, GETDATE()) AS DATE)
                    THEN B.qud_cantrecha ELSE 0 END) AS total_dia_actual,
                -- Total del mismo día de la semana anterior
                SUM(CASE
                    WHEN CAST({emb} AS DATE)
                         = CAST(DATEADD(DAY, -8, GETDATE()) AS DATE)
                    THEN B.qud_cantrecha ELSE 0 END) AS total_dia_semana_anterior,
                -- Diferencia absoluta
                ABS(
                    SUM(CASE WHEN CAST({emb} AS DATE)
                                  = CAST(DATEADD(DAY, -1, GETDATE()) AS DATE)
                        THEN B.qud_cantrecha ELSE 0 END)
                  - SUM(CASE WHEN CAST({emb} AS DATE)
                                  = CAST(DATEADD(DAY, -8, GETDATE()) AS DATE)
                        THEN B.qud_cantrecha ELSE 0 END)
                ) AS diferencia,
                -- Porcentaje de diferencia (evitar división por cero)
                CASE
                    WHEN SUM(CASE WHEN CAST({emb} AS DATE)
                                       = CAST(DATEADD(DAY, -8, GETDATE()) AS DATE)
                             THEN B.qud_cantrecha ELSE 0 END) = 0 THEN NULL
                    ELSE ROUND(
                        (
                            CAST(
                                SUM(CASE WHEN CAST({emb} AS DATE)
                                              = CAST(DATEADD(DAY, -1, GETDATE()) AS DATE)
                                    THEN B.qud_cantrecha ELSE 0 END)
                              - SUM(CASE WHEN CAST({emb} AS DATE)
                                              = CAST(DATEADD(DAY, -8, GETDATE()) AS DATE)
                                    THEN B.qud_cantrecha ELSE 0 END)
                            AS FLOAT)
                          / SUM(CASE WHEN CAST({emb} AS DATE)
                                          = CAST(DATEADD(DAY, -8, GETDATE()) AS DATE)
                                THEN B.qud_cantrecha ELSE 0 END)
                        ) * 100, 1)
                END AS porcentaje_diferencia
            FROM tb_mstr_quejas A JOIN tb_det_quejas B ON A.que_folio = B.que_folio 
            WHERE A.que_status <> 'C'
            ";
        }

        // ─── SQL: Totales por semana ──────────────────────────────────────────────
        // Semana ISO: DATEPART(ISO_WEEK, fecha)
        private string SqlTotalesSemana(string embarque)
        {
            string emb = (embarque == "0") ? "A.que_fecha" : "A.que_fechaemb";

            return $@"
                SELECT 
                DATEPART(WEEK, GETDATE()) AS semana,
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE())
                    THEN B.qud_cantrecha ELSE 0
                END) AS total_semana_actual,
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE()) - 1
                    THEN B.qud_cantrecha ELSE 0
                END) AS total_semana_anterior,
                ABS(SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE())
                    THEN B.qud_cantrecha ELSE 0
                END) -
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE()) - 1
                    THEN B.qud_cantrecha ELSE 0
                END)) AS diferencia,
                ROUND((CAST(SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE())
                    THEN B.qud_cantrecha ELSE 0
                END) -
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE()) - 1
                    THEN B.qud_cantrecha ELSE 0
                END) AS FLOAT) 
                / SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                         AND A.que_semana = DATEPART(WEEK, GETDATE()) - 1
                    THEN B.qud_cantrecha ELSE 0
                END)) * 100, 1) AS porcentaje_diferencia
            FROM tb_mstr_quejas A
            JOIN tb_det_quejas B ON A.que_folio = B.que_folio
            WHERE 
                A.que_status <> 'C'
                AND YEAR(A.que_fecha) = YEAR(GETDATE())
                AND A.que_semana IN (DATEPART(WEEK, GETDATE()), DATEPART(WEEK, GETDATE()) - 1);
                ";

            //    return $@"
            //    SELECT
            //        -- Total semana actual (misma semana que ayer)
            //        SUM(CASE
            //            WHEN DATEPART(ISO_WEEK, {emb})
            //                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
            //             AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //            THEN B.qud_cantrecha ELSE 0 END) AS total_semana_actual,
            //        -- Total semana anterior
            //        SUM(CASE
            //            WHEN DATEPART(ISO_WEEK, {emb})
            //                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE())) - 1
            //             AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //            THEN B.qud_cantrecha ELSE 0 END) AS total_semana_anterior,
            //        -- Diferencia absoluta
            //        ABS(
            //            SUM(CASE
            //                WHEN DATEPART(ISO_WEEK, {emb})
            //                     = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
            //                 AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                THEN B.qud_cantrecha ELSE 0 END)
            //          - SUM(CASE
            //                WHEN DATEPART(ISO_WEEK, {emb})
            //                     = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE())) - 1
            //                 AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                THEN B.qud_cantrecha ELSE 0 END)
            //        ) AS diferencia,
            //        -- Porcentaje de diferencia
            //        CASE
            //            WHEN SUM(CASE
            //                     WHEN DATEPART(ISO_WEEK, {emb})
            //                          = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE())) - 1
            //                      AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                     THEN B.qud_cantrecha ELSE 0 END) = 0 THEN NULL
            //            ELSE ROUND(
            //                (
            //                    CAST(
            //                        SUM(CASE
            //                            WHEN DATEPART(ISO_WEEK, {emb})
            //                                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
            //                             AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                            THEN B.qud_cantrecha ELSE 0 END)
            //                      - SUM(CASE
            //                            WHEN DATEPART(ISO_WEEK, {emb})
            //                                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE())) - 1
            //                             AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                            THEN B.qud_cantrecha ELSE 0 END)
            //                    AS FLOAT)
            //                  / SUM(CASE
            //                        WHEN DATEPART(ISO_WEEK, {emb})
            //                             = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE())) - 1
            //                         AND YEAR({emb}) = YEAR(DATEADD(DAY, -1, GETDATE()))
            //                        THEN B.qud_cantrecha ELSE 0 END)
            //                ) * 100, 0)
            //        END AS porcentaje_diferencia
            //    FROM tb_mstr_quejas A JOIN tb_det_quejas B ON A.que_folio = B.que_folio 
            //    WHERE A.que_status <> 'C' 
            //";
        }

        // ─── SQL: Comparativo anual por semana ────────────────────────────────────
        //private string SqlComparativoAnual()
        //{
        //    return @"
        //    SELECT
        //        -- Total semana actual del año en curso
        //        SUM(CASE
        //            WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //             AND YEAR(fecha_registro) = YEAR(GETDATE())
        //            THEN cajas_rechazadas ELSE 0 END) AS total_semana_año_actual,

        //        -- Total misma semana del año anterior
        //        SUM(CASE
        //            WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //             AND YEAR(fecha_registro) = YEAR(GETDATE()) - 1
        //            THEN cajas_rechazadas ELSE 0 END) AS total_semana_año_anterior,

        //        -- Diferencia absoluta
        //        ABS(
        //            SUM(CASE
        //                WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                     = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                 AND YEAR(fecha_registro) = YEAR(GETDATE())
        //                THEN cajas_rechazadas ELSE 0 END)
        //          - SUM(CASE
        //                WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                     = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                 AND YEAR(fecha_registro) = YEAR(GETDATE()) - 1
        //                THEN cajas_rechazadas ELSE 0 END)
        //        ) AS diferencia,

        //        -- Porcentaje de diferencia
        //        CASE
        //            WHEN SUM(CASE
        //                     WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                          = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                      AND YEAR(fecha_registro) = YEAR(GETDATE()) - 1
        //                     THEN cajas_rechazadas ELSE 0 END) = 0 THEN NULL
        //            ELSE ROUND(
        //                (
        //                    CAST(
        //                        SUM(CASE
        //                            WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                             AND YEAR(fecha_registro) = YEAR(GETDATE())
        //                            THEN cajas_rechazadas ELSE 0 END)
        //                      - SUM(CASE
        //                            WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                                 = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                             AND YEAR(fecha_registro) = YEAR(GETDATE()) - 1
        //                            THEN cajas_rechazadas ELSE 0 END)
        //                    AS FLOAT)
        //                  / SUM(CASE
        //                        WHEN DATEPART(ISO_WEEK, fecha_registro)
        //                             = DATEPART(ISO_WEEK, DATEADD(DAY, -1, GETDATE()))
        //                         AND YEAR(fecha_registro) = YEAR(GETDATE()) - 1
        //                        THEN cajas_rechazadas ELSE 0 END)
        //                ) * 100, 2)
        //        END AS porcentaje_diferencia

        //    FROM dbo.quejas_calidad;   -- <-- Cambia al nombre real de tu tabla/vista
        //";
        //}

        // ─── Helpers ──────────────────────────────────────────────────────────────
        private string SqlComparativoSemanas()
        {
            return @"
                SELECT A.que_semana AS semana, 
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE())
                    THEN B.qud_cantrecha ELSE 0
                    END) AS anio_actual,
                SUM(CASE
                    WHEN YEAR(A.que_fecha) = YEAR(GETDATE()) - 1
                    THEN B.qud_cantrecha ELSE 0
                    END) AS anio_anterior
                FROM tb_mstr_quejas A JOIN tb_det_quejas B ON A.que_folio = B.que_folio 
                WHERE A.que_status <> 'C' 
                    AND A.que_semana > 0 
                    AND YEAR(A.que_fecha) IN (YEAR(GETDATE()), YEAR(GETDATE()) - 1) 
                    AND (YEAR(A.que_fecha) = YEAR(GETDATE())  OR A.que_semana <= DATEPART(WEEK, GETDATE()))
                GROUP BY A.que_semana 
                ORDER BY semana
            ";
        }

        /// <summary>Ejecuta un SQL y devuelve un DataTable.</summary>
        private DataTable EjecutarConsulta(SqlConnection conn, string sql)
        {
            DataTable dt = new DataTable();
            using (SqlCommand cmd = new SqlCommand(sql, conn))
            using (SqlDataAdapter da = new SqlDataAdapter(cmd))
            {
                da.Fill(dt);
            }
            return dt;
        }

        /// <summary>Serializa un DataTable a JSON array sin dependencias externas.</summary>
        private string SerializarTabla(DataTable dt)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[");

            for (int i = 0; i < dt.Rows.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{");

                for (int j = 0; j < dt.Columns.Count; j++)
                {
                    if (j > 0) sb.Append(",");
                    string colName = dt.Columns[j].ColumnName;
                    object val = dt.Rows[i][j];

                    sb.Append(QuoteJson(colName));
                    sb.Append(":");
                    sb.Append(SerializarValor(val));
                }

                sb.Append("}");
            }

            sb.Append("]");
            return sb.ToString();
        }

        /// <summary>Serializa un valor individual al tipo JSON correcto.</summary>
        private string SerializarValor(object val)
        {
            if (val == null || val == DBNull.Value) return "null";

            Type t = val.GetType();

            if (t == typeof(bool)) return ((bool)val) ? "true" : "false";
            if (t == typeof(int)) return val.ToString();
            if (t == typeof(long)) return val.ToString();
            if (t == typeof(short)) return val.ToString();
            if (t == typeof(double)) return ((double)val).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(float)) return ((float)val).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(decimal)) return ((decimal)val).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(DateTime)) return QuoteJson(((DateTime)val).ToString("yyyy-MM-dd HH:mm:ss"));

            // Cadena: escapar caracteres especiales JSON
            return QuoteJson(val.ToString());
        }

        /// <summary>Envuelve una cadena en comillas dobles y escapa caracteres JSON.</summary>
        private string QuoteJson(string s)
        {
            if (s == null) return "null";
            return "\"" + s
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\t", "\\t")
                + "\"";
        }



        public bool IsReusable
        {
            get
            {
                return false;
            }
        }
    }
}