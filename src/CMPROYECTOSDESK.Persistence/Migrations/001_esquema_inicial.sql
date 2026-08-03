-- Esquema inicial de CMPROYECTOSDESK (§21).
-- Las claves primarias son GUID en texto: el árbol se exporta e importa (§25) y se fusiona
-- entre equipos, y con enteros autoincrementales cualquier fusión provocaría colisiones.

CREATE TABLE Nodes (
    Id           TEXT    NOT NULL PRIMARY KEY,
    ParentId     TEXT    NULL REFERENCES Nodes(Id) ON DELETE CASCADE,
    NodeType     INTEGER NOT NULL DEFAULT 0,
    CustomName   TEXT    NOT NULL DEFAULT '',
    OriginalName TEXT    NULL,
    Icon         TEXT    NULL,
    Color        TEXT    NULL,
    SortOrder    INTEGER NOT NULL DEFAULT 0,
    IsExpanded   INTEGER NOT NULL DEFAULT 0,
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);

-- El árbol se lee siempre por rama y en orden: este índice es el que sostiene esa lectura
-- y el que evita reordenar en memoria miles de nodos.
CREATE INDEX IX_Nodes_ParentId_SortOrder ON Nodes(ParentId, SortOrder);

CREATE TABLE Resources (
    Id                    TEXT    NOT NULL PRIMARY KEY,
    NodeId                TEXT    NOT NULL REFERENCES Nodes(Id) ON DELETE CASCADE,
    ResourceType          INTEGER NOT NULL DEFAULT 0,
    Path                  TEXT    NULL,
    Url                   TEXT    NULL,
    ExecutablePath        TEXT    NULL,
    Arguments             TEXT    NULL,
    WorkingDirectory      TEXT    NULL,
    PreferredApplication  TEXT    NULL,
    BrowserProfile        TEXT    NULL,
    OpenBehavior          INTEGER NOT NULL DEFAULT 0,
    CloseBehavior         INTEGER NOT NULL DEFAULT 0,
    LastKnownWindowHandle INTEGER NULL,
    LastKnownProcessId    INTEGER NULL,
    LastKnownProcessName  TEXT    NULL,
    LastKnownWindowTitle  TEXT    NULL,
    LastOpenedAt          TEXT    NULL,
    LastClosedAt          TEXT    NULL
);

-- Un nodo tiene como mucho un recurso: el índice único lo garantiza en la propia base de
-- datos, no solo en el código.
CREATE UNIQUE INDEX IX_Resources_NodeId ON Resources(NodeId);

-- La búsqueda por ruta y por URL es la que resuelve «¿ya está abierto esto?» (§13).
CREATE INDEX IX_Resources_Path ON Resources(Path);
CREATE INDEX IX_Resources_Url ON Resources(Url);

CREATE TABLE WindowLayouts (
    Id          TEXT    NOT NULL PRIMARY KEY,
    ResourceId  TEXT    NOT NULL REFERENCES Resources(Id) ON DELETE CASCADE,
    MonitorId   TEXT    NULL,
    X           INTEGER NOT NULL DEFAULT 0,
    Y           INTEGER NOT NULL DEFAULT 0,
    Width       INTEGER NOT NULL DEFAULT 0,
    Height      INTEGER NOT NULL DEFAULT 0,
    WindowState INTEGER NOT NULL DEFAULT 0,
    DpiScale    REAL    NOT NULL DEFAULT 1.0
);

CREATE INDEX IX_WindowLayouts_ResourceId ON WindowLayouts(ResourceId);

CREATE TABLE Settings (
    Key   TEXT NOT NULL PRIMARY KEY,
    Value TEXT NOT NULL
);

CREATE TABLE Tags (
    Id    TEXT NOT NULL PRIMARY KEY,
    Name  TEXT NOT NULL,
    Color TEXT NULL
);

CREATE UNIQUE INDEX IX_Tags_Name ON Tags(Name);

CREATE TABLE NodeTags (
    NodeId TEXT NOT NULL REFERENCES Nodes(Id) ON DELETE CASCADE,
    TagId  TEXT NOT NULL REFERENCES Tags(Id) ON DELETE CASCADE,
    PRIMARY KEY (NodeId, TagId)
);
