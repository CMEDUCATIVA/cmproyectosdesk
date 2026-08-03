-- Grupos de pestañas: un vínculo que no es una página sino una ventana entera de navegador
-- con todo lo que tenía abierto.
--
-- Las direcciones van en una columna propia y separadas por saltos de línea. No en
-- Arguments, aunque acaben siendo los argumentos del navegador: Arguments es lo que el
-- usuario quiera pasarle a un programa, y esto es contenido del vínculo. Y no en una tabla
-- aparte porque nunca se consultan de una en una: se leen todas juntas o ninguna.
--
-- Un salto de línea es separador seguro: una URL no puede contenerlo.

ALTER TABLE Resources ADD COLUMN TabUrls TEXT;
