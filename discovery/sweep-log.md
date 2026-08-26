# Sweep log (Phase A)

A sweep that ran and found nothing is a result. A sweep that was skipped is not — the
distinction is recorded here so a later reader can tell which one they are looking at.

| Sweep | Name | Method | Hits | Result | Note |
|---|---|---|---|---|---|
| S1 | Screen / form inventory | Roslyn: classes deriving from System.Windows.Forms.Form; control graph from field and local declarations of Control-derived types | 5 | hits | Adapted: no .Designer.cs files exist — UI is constructed imperatively in constructors. |
| S2 | Event-handler enumeration | Roslyn: '+=' assignments whose left symbol is an event; right side resolved as method group or anonymous function | 12 | hits | 4 of 12 handlers are lambdas. Non-button triggers are included (a DataGridView SelectionChanged fires a business rule). |
| S3 | Static call graph | Roslyn semantic-model callee resolution, restricted to callees with source declarations | 42 | hits | No reflection, DI or late binding exists in this codebase, so resolution is complete rather than over-approximate. |
| S4/S5 | Data-access site extraction and SQL parsing | Roslyn: *Command construction sites; command text resolved as constant or traced one hop to calling sites; Oracle-dialect statement parse | 5 | hits | Probe result: 100% of statements are literal with named binds. No concatenation, no query builder — the DB-side capture fallback is not required. |
| M1 | Modal navigation mapper (added) | Roslyn: ShowDialog/Show invocations on Form-derived receivers, attributed to the enclosing handler (including lambda handlers) | 4 | hits | Not present in the source methodology; without it this application has no journey spine. |
| S6 | Schema and constraint pull | DDL parse of database/*.sql (CREATE TABLE, REFERENCES, CHECK IN, DEFAULT) | 5 | hits | Schema is in the repository as DDL, so this is a file parse rather than a live DBA_* pull. No triggers and no CREATE JOB exist in the DDL. |
| S4b/S5b | PL/SQL routine and embedded-SQL extraction | Package-body parse: FUNCTION/PROCEDURE blocks, SELECT INTO / DML inside bodies | 5 | hits | Adaptation: in-database logic is a data-access site, not an opaque endpoint. |
| S6b | Seed and setup script DML (added) | Statement split over database/**/*.sql files that contain no routine definitions | 25 | hits | Labelled seed-tooling and excluded from the application write set, so that a table written only by seed data is still reported as having no application writer. |
| S7 | Job and timer inventory | Pattern scan across all source, SQL, project and configuration files of the system under discovery (the pipeline's own sources are excluded) | 0 | **evidenced zero** | No scheduler jobs, service timers or Task Scheduler definitions. Note that database/seed/generate_schedules.sql is an anonymous PL/SQL block that looks like batch process logic and is in fact seed tooling — classified explicitly so it is not migrated as a job. |
| S8 | Queue topology | Pattern scan across all source, SQL, project and configuration files of the system under discovery (the pipeline's own sources are excluded) | 0 | **evidenced zero** | No messaging of any kind. Evidence class E3 is empty for this system. |
| S9 | External integration sites | Pattern scan across all source, SQL, project and configuration files of the system under discovery (the pipeline's own sources are excluded) | 0 | **evidenced zero** | No HTTP/WCF/SOAP clients and no endpoints in configuration. The only out-of-process boundary is Oracle, so evidence class E5 is empty. |
| S10 | Shared-library fan-in | ProjectReference graph across the solution | 1 | hits | 2 projects, 1 project reference(s): ParityCorpusGenerator → LendingDesk. No load-bearing shared library exists, so fan-in cannot be used to prioritise the slice the way the source methodology assumes. |
| M3 | Configuration-key reachability (added) | Parse *.config add/@key and add/@name; search source for the literal key | 3 | hits | 2 of 3 keys are never read. |
| S12 | Business-rule candidates | Roslyn matchers: guard-clause rejects, descending band ladders, product-keyed conditional chains, threshold constants, rounding/precision sites | 23 | hits | Retuned for this codebase: rules are guard clauses and nested ternaries in code-behind, not a rules engine. |
| M2 | Cross-copy rule equivalence (added) | Decision-table diff over shared thresholds; comparison artifact generated rather than asserted | 2 | hits | — |
| E6 | Runtime confirmation of in-database rules | PKG_LENDING routines executed over a boundary matrix against the live Oracle instance; observed results recorded as golden records | 100 | hits | CALC_LATE_FEE: 80 cases; GET_PAYOFF_AMOUNT: 20 cases |
| P1 | Parity-corpus coverage | Match rule owner method names against parity/golden/*.json | 6 | hits | 24 of 30 located rules have no golden record. |
| S11 | Reachability | Entry-point closure over the S3 call graph, seeded with Main, screen constructors and every wired event handler | 0 | **evidenced zero** | No unreached methods. Unusually trustworthy here because there is no reflection to under-approximate the graph. |

### S7 patterns

- `DBA_SCHEDULER`
- `DBMS_SCHEDULER`
- `CREATE\s+JOB`
- `System\.Timers\.Timer`
- `System\.Threading\.Timer`
- `ServiceBase`
- `<Task\b`
- `crontab`
- `Quartz`

### S8 patterns

- `RabbitMQ`
- `IModel\b`
- `BasicPublish`
- `routingKey`
- `ExchangeDeclare`
- `System\.Messaging`
- `MSMQ`
- `ServiceBusClient`
- `KafkaProducer`
- `IBusControl`

### S9 patterns

- `HttpClient`
- `WebRequest`
- `WebClient`
- `System\.ServiceModel`
- `ChannelFactory`
- `SoapHttpClientProtocol`
- `RestClient`
- `<endpoint\b`
- `https?://`

