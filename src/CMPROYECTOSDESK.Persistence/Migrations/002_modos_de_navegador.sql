-- Modos de apertura del navegador (§14). Van como columnas propias y no dentro de
-- Arguments: son opciones de CMPROYECTOSDESK, no argumentos que se pasen al programa, y cada
-- navegador los expresa con una bandera distinta.

ALTER TABLE Resources ADD COLUMN OpenInAppMode INTEGER NOT NULL DEFAULT 0;
ALTER TABLE Resources ADD COLUMN OpenInPrivateWindow INTEGER NOT NULL DEFAULT 0;
