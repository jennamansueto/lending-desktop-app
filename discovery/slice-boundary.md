# Slice boundary proposal

Target architecture: PostgreSQL, a .NET 8 service layer, Temporal orchestration, a React UI.
The question this artifact answers is not what the target looks like but where the first cut
can be made without taking on work whose behaviour nobody in this repository can describe.

## What the evidence bounds

- Tables this application writes: `LOAN_APPLICATION`.
- Tables it only reads: `LOAN`, `BORROWER`, `PAYMENT_SCHEDULE`, `PAYMENT`.
- Screens: 5. Rules located: 30, of which 13 have a golden record and 17 do not.
- Open boundary questions: 12.

The write set is one table. That is the single most important number here: a slice that
writes one table can run alongside the legacy system without a two-way sync, and every other
table it touches is somebody else's system of record for the duration of the migration.

## Slice 1 — application intake and pricing

| Component | Contents | Evidence |
|---|---|---|
| React UI | Borrower Lookup, New Loan Application, Contoso Commercial Lending Desk v3.8.2, Pricing & Amortization | `discovery/journey-graph.md` |
| .NET 8 services | Eligibility (12 rules), pricing (7), amortization (2), prequalification (1) | `discovery/rule-catalogue.md` |
| PostgreSQL | Writes `LOAN_APPLICATION`; reads `LOAN`, `BORROWER`, `PAYMENT_SCHEDULE`, `PAYMENT` from the Oracle system of record until its owner is identified | `discovery/matrices.md` |
| Temporal | Nothing yet — see below | `discovery/unresolved-register.md` |

## Why Temporal has nothing to orchestrate in slice 1

Temporal is the right home for the application lifecycle, and the lifecycle is exactly the
part of this system that is not in this repository. The evidence:

- LOAN_APPLICATION is written by this application and read by nothing in it. What consumes LOAN_APPLICATION, and is that consumer in the migration slice or outside it? (`UNR-1e32af50`)
- LOAN_APPLICATION.STATUS takes the value 'FUNDED' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'FUNDED'? (`UNR-520e964f`)
- LOAN_APPLICATION.STATUS takes the value 'DECLINED' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'DECLINED'? (`UNR-cba9de0e`)
- LOAN.STATUS takes the value 'ACTIVE' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'ACTIVE'? (`UNR-ba9335a2`)

Writing a workflow across those transitions would mean inventing them. The workflow can be
specified as soon as the register is answered, and not before.

## What must not move yet

| Out of slice | Reason | Evidence |
|---|---|---|
| LOAN | read-only here; the writer is outside this repository, so moving it would move a system of record nobody has scoped | `UNR-ce70a60e` |
| BORROWER | read-only here; the writer is outside this repository, so moving it would move a system of record nobody has scoped | `UNR-bee6b77f` |
| PAYMENT_SCHEDULE | read-only here; the writer is outside this repository, so moving it would move a system of record nobody has scoped | `UNR-2d32ffc7` |
| PAYMENT | read-only here; the writer is outside this repository, so moving it would move a system of record nobody has scoped | `UNR-d37a7239` |
| `PKG_LENDING` (7 rules) | in-database logic over tables this application never writes, so it cannot move before its data producer does; behaviour is now captured by the runtime corpus, which makes it portable when the owner is known | `discovery/runtime-evidence.md` |

## Sequencing

1. Close the parity gap before writing target code: every rule without a golden record is a
   rule whose reimplementation cannot be shown to be correct.
2. Take slice 1 as scoped above, running against the Oracle system of record for reads.
3. Answer the boundary questions, then specify the Temporal workflow from the answers.
4. Move servicing only once its owner and its data producer are identified.

## Decisions this proposal does not make

- Whether penny-for-penny parity is required. The legacy pricing path computes a decimal
  result through a binary `Math.Pow`, and rounds half-away-from-zero on both sides of the
  language boundary. Reproducing that is a deliberate choice to carry a defect forward; the
  golden corpus is written either way, but which side it locks in is a business decision.
- Who owns funding, servicing and the decline audit trail. Until that is answered the slice
  boundary above is the largest one the evidence supports.

