-- Memoria de los programas vinculados.
--
-- Un programa vinculado guardaba su ejecutable, pero no con qué estaba arrancado. Al
-- cerrarse, el panel podía relanzar «Word» pero no «Word con este documento», porque la
-- línea de órdenes solo se le puede preguntar al proceso mientras vive.
--
-- Estas dos columnas guardan lo que se observa mientras el programa está abierto, para que
-- sobreviva a su cierre. Son observación, no configuración: si el usuario ha puesto sus
-- propios argumentos en Arguments, mandan aquellos.

ALTER TABLE Resources ADD COLUMN LastCommandLine TEXT;
ALTER TABLE Resources ADD COLUMN LastWorkingDirectory TEXT;
