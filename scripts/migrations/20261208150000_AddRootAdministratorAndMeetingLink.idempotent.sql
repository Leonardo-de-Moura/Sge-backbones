START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208150000_AddRootAdministratorAndMeetingLink') THEN
    ALTER TABLE usuarios ADD administrador_raiz boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208150000_AddRootAdministratorAndMeetingLink') THEN
    CREATE UNIQUE INDEX ux_usuarios_admin_raiz ON usuarios (administrador_raiz) WHERE administrador_raiz = TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208150000_AddRootAdministratorAndMeetingLink') THEN
    ALTER TABLE eventos ADD link_reuniao character varying(2048) NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208150000_AddRootAdministratorAndMeetingLink') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261208150000_AddRootAdministratorAndMeetingLink', '6.0.33');
    END IF;
END $EF$;
COMMIT;

