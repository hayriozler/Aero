# Aero.TextMessageParser.Migrations

EF Core migrations for `TextMessageParserDbContext` (schema `ops`: `TextMessages`, the error tables and the three `*Event` tables). The history table is in the same schema (`ops.MigrationHistory`).

The project is a console application so that it can both generate migrations (`dotnet ef`) and apply them.

## Add a migration

Run from the solution root. Build first, `--no-build` uses the last build output.

```
dotnet build src/TextMessageParser/Aero.TextMessageParser.Migrations
dotnet ef migrations add <Name> --project src/TextMessageParser/Aero.TextMessageParser.Migrations --output-dir Migrations --no-build
```

The design time factory uses a dummy connection string, no database is needed to add a migration. Rebuild before running the application, otherwise the new migration is not found.

## Apply migrations

The connection string is read from, in order of precedence, the command line, the user secrets and the environment variables.

```
dotnet run --project src/TextMessageParser/Aero.TextMessageParser.Migrations -- "--ConnectionStrings:textmessageparser=Host=localhost;Database=textmessageparser;Username=postgres;Password=<password>"
```

The same value can be set as `ConnectionStrings__textmessageparser` or with `dotnet user-secrets set ConnectionStrings:textmessageparser "<value>"` in the project folder.

## A database created by an older version

The older migrations were removed and the model starts from a new baseline. The baseline creates every table, so it does not upgrade an existing parser database: apply it to an empty one. Before replacing a database, let the parser publish all its events, or the unpublished ones are lost.
