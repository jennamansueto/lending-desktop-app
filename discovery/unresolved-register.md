# Unresolved register

A claim of zero unknowns would itself be a defect. Each entry has an escalation path and
needs an owner before discovery can be called done.

## inferred-edge-refused

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-e2240c6b` | This application writes LOAN_APPLICATION and only ever reads LOAN, so a handoff from LOAN_APPLICATION to LOAN is the natural inference and a foreign key (LOAN.APP_ID) is consistent with it, but no code path in this repository performs it. It is therefore NOT recorded as an edge. What moves a record from LOAN_APPLICATION to LOAN? | SME | UNASSIGNED | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44`<br>`src/LendingDesk/Forms/LoanApplicationForm.cs:169`<br>`database/plsql/pkg_lending.sql:53`<br>`database/plsql/pkg_lending.sql:62`<br>`database/plsql/pkg_lending.sql:63` |
| `UNR-484252ef` | This application writes LOAN_APPLICATION and only ever reads BORROWER, so a handoff from LOAN_APPLICATION to BORROWER is the natural inference — but no foreign key and no code path in this repository performs it. It is therefore NOT recorded as an edge. What moves a record from LOAN_APPLICATION to BORROWER? | SME | UNASSIGNED | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44`<br>`src/LendingDesk/Forms/LoanApplicationForm.cs:169` |
| `UNR-b6a46d3a` | This application writes LOAN_APPLICATION and only ever reads PAYMENT_SCHEDULE, so a handoff from LOAN_APPLICATION to PAYMENT_SCHEDULE is the natural inference — but no foreign key and no code path in this repository performs it. It is therefore NOT recorded as an edge. What moves a record from LOAN_APPLICATION to PAYMENT_SCHEDULE? | SME | UNASSIGNED | `src/LendingDesk/Forms/StatementsForm.cs:47`<br>`src/LendingDesk/Forms/LoanApplicationForm.cs:169`<br>`database/plsql/pkg_lending.sql:55` |
| `UNR-6a7bed20` | This application writes LOAN_APPLICATION and only ever reads PAYMENT, so a handoff from LOAN_APPLICATION to PAYMENT is the natural inference — but no foreign key and no code path in this repository performs it. It is therefore NOT recorded as an edge. What moves a record from LOAN_APPLICATION to PAYMENT? | SME | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:169`<br>`database/plsql/pkg_lending.sql:71` |

## no-parity-coverage

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-b049cb6d` | Rule BR-ELIG-c8c9c9e5 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:83` |
| `UNR-eca850a9` | Rule BR-ELIG-c9385809 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:88` |
| `UNR-543f4150` | Rule BR-ELIG-9b942ade (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:96` |
| `UNR-81ffc38c` | Rule BR-ELIG-0d645064 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:106` |
| `UNR-682fa39c` | Rule BR-ELIG-874fc535 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:116` |
| `UNR-ef8584ba` | Rule BR-ELIG-fae637af (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:123` |
| `UNR-2b290786` | Rule BR-ELIG-bb2cee0f (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:130` |
| `UNR-8041e768` | Rule BR-ELIG-739de34e (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:137` |
| `UNR-0565b55c` | Rule BR-ELIG-899e36a7 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:95` |
| `UNR-631956eb` | Rule BR-ELIG-a8471c46 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:115` |
| `UNR-0428c346` | Rule BR-ELIG-7b8d2e2c (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:129` |
| `UNR-168a7c39` | Rule BR-ELIG-6616e077 (Eligibility) has no golden record, so nothing will detect a behavioural change when it is reimplemented. | runtime | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:179` |

## orphan-reader

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-ce70a60e` | LOAN is read by this application but written by nothing in it. Which system populates LOAN? Until that is answered the write set of the slice is unbounded. | SME | UNASSIGNED | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44`<br>`database/plsql/pkg_lending.sql:53`<br>`database/plsql/pkg_lending.sql:62`<br>`database/plsql/pkg_lending.sql:63`<br>`database/seed/generate_schedules.sql:16`<br>`database/seed/generate_schedules.sql:46`<br>`database/seed/seed_data.sql:20`<br>`database/seed/seed_data.sql:21`<br>`database/seed/seed_data.sql:22`<br>`database/seed/seed_data.sql:23`<br>`database/seed/seed_data.sql:24` |
| `UNR-bee6b77f` | BORROWER is read by this application but written by nothing in it. Which system populates BORROWER? Until that is answered the write set of the slice is unbounded. | SME | UNASSIGNED | `src/LendingDesk/Forms/BorrowerLookupForm.cs:44`<br>`database/seed/seed_data.sql:3`<br>`database/seed/seed_data.sql:4`<br>`database/seed/seed_data.sql:5`<br>`database/seed/seed_data.sql:6`<br>`database/seed/seed_data.sql:7`<br>`database/seed/seed_data.sql:8`<br>`database/seed/seed_data.sql:9`<br>`database/seed/seed_data.sql:10` |
| `UNR-2d32ffc7` | PAYMENT_SCHEDULE is read by this application but written by nothing in it. Which system populates PAYMENT_SCHEDULE? Until that is answered the write set of the slice is unbounded. | SME | UNASSIGNED | `src/LendingDesk/Forms/StatementsForm.cs:47`<br>`database/plsql/pkg_lending.sql:55`<br>`database/seed/generate_schedules.sql:38` |
| `UNR-d37a7239` | PAYMENT is read by this application but written by nothing in it. Which system populates PAYMENT? Until that is answered the write set of the slice is unbounded. | SME | UNASSIGNED | `database/plsql/pkg_lending.sql:71`<br>`database/seed/seed_data.sql:27`<br>`database/seed/seed_data.sql:28`<br>`database/seed/seed_data.sql:29`<br>`database/seed/seed_data.sql:30`<br>`database/seed/seed_data.sql:31` |

## orphan-writer

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-1e32af50` | LOAN_APPLICATION is written by this application and read by nothing in it. What consumes LOAN_APPLICATION, and is that consumer in the migration slice or outside it? | SME | UNASSIGNED | `src/LendingDesk/Forms/LoanApplicationForm.cs:169`<br>`database/seed/seed_data.sql:12`<br>`database/seed/seed_data.sql:13`<br>`database/seed/seed_data.sql:14`<br>`database/seed/seed_data.sql:15`<br>`database/seed/seed_data.sql:16`<br>`database/seed/seed_data.sql:17`<br>`database/seed/seed_data.sql:18` |

## plaintext-credential

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-d662ed1c` | Connection string 'LendingDb' carries a plaintext database password in version control. Needs a secret-management decision before the target service layer is stood up. | SME | UNASSIGNED | `src/LendingDesk/App.config:4` |

## unproduced-status-value

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-520e964f` | LOAN_APPLICATION.STATUS takes the value 'FUNDED' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'FUNDED'? | SME | UNASSIGNED | `database/schema.sql:14` |
| `UNR-cba9de0e` | LOAN_APPLICATION.STATUS takes the value 'DECLINED' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'DECLINED'? | SME | UNASSIGNED | `database/schema.sql:14` |
| `UNR-ba9335a2` | LOAN.STATUS takes the value 'ACTIVE' in seeded data, but no statement in this repository ever writes it. Which actor performs the transition to 'ACTIVE'? | SME | UNASSIGNED | `database/schema.sql:27` |

## unread-config-key

| ID | Question | Escalation | Owner | Evidence |
|---|---|---|---|---|
| `UNR-9ff99789` | Configuration key 'Environment' (= PROD) is never read by any code path. Confirm it is vestigial before carrying it into the target configuration. | SME | UNASSIGNED | `src/LendingDesk/App.config:9` |
| `UNR-ba44f846` | Configuration key 'StatementExportPath' (= C:\LendingDesk\Exports) is never read by any code path. Confirm it is vestigial before carrying it into the target configuration. | SME | UNASSIGNED | `src/LendingDesk/App.config:10` |

