# SQL reports

The **SQL editor** reads saved inventory and history.
SQL is a query language for asking questions about data.
You can start with a built-in example without writing a query yourself.

## Run an example

1. Open **Tools > SQL editor**. It starts with the simple **Rooms by name**
   example loaded.
2. In the sidebar beside the editor, choose **Examples**.
3. Choose an example. Read its level (**Simple**, **Medium**
   or **Advanced**), purpose and SQL preview, then choose **Load into editor**.
   Loading never runs the query.
4. Choose **Run**.
5. Read the **Results** table and the status message.
6. Choose **Cancel** if you need to stop the query.

If loading an example replaced a query you had typed, choose **Restore
previous query** under the editor to get it back. The link disappears once you
edit the loaded example.

[![SQL editor with a completed SELECT and one synthetic device-name result](../screenshots/manual/sql.png)](../screenshots/manual/sql.png)

*The SELECT completed against an isolated fixture database, not a user's inventory.
[Screenshot sources](screenshots.md).*

A **schema** describes available tables/views and columns.
The sidebar's **Schema** tab lists the **query-ready views** in groups such as
**People & rooms** and **History**. Expand a view to see what one row means and
its columns: **KEY** marks columns that identify a row, and an arrow such as
**→ r_people** shows which view a column joins. Select a view or column name to
insert it into your query; nothing runs until you choose **Run**. Use
**Filter views and columns** to find a name quickly. **Storage tables
(advanced)** separately lists the supported underlying tables; prefer the
query-ready views. This does not grant access to other database tables or
change the editor's read-only limits. In narrow windows the sidebar moves below
the results.

Run and Cancel stay beside the right-aligned status. The result table fills the
available content width; scroll it horizontally when there are many columns.

## A simple equipment report

This example lists current saved assignments, not human presence:

```sql
SELECT a.device_kind, a.device_id,
       p.name AS person, r.name AS room
FROM r_assignments a
LEFT JOIN r_people p ON p.person_id = a.person_id
LEFT JOIN r_rooms r ON r.room_id = a.room_id;
```

`LEFT JOIN` keeps a device's assignment row even if a person or room is missing.
`NULL` means a missing value, not the word "NULL" stored as a name.

## What the editor can and cannot do

The editor accepts **one read-only SELECT statement**, including supported
common table expressions. It cannot edit, delete, attach, or create databases.
Unsupported commands and functions produce an error.

It reads a consistent snapshot of **persisted data**.
It does not read unsaved drafts or continuously changing scanner objects.
A committed partial scan can update saved aggregates, but
`r_scan_history` contains completed-scan history only.

| Limit | What to expect |
| --- | --- |
| 5 seconds | A query that exceeds the time budget reports an error. |
| 1,000 rows | More rows produce explicit result truncation. |
| 1 MiB of results | Oversized results stop at a whole-row boundary with feedback. |
| 64 columns | Wider requests fail explicitly. |
| Long cell values | The UI can shorten previews separately from result completeness. |

Do not treat a truncated result as the full dataset.
Use a narrower query, selected columns, or a `WHERE` condition.

Missing inventory, a busy database, or invalid SQL is an error, not an empty
successful report. Let a save finish before retrying a busy query.
Leaving the tool or closing the app cancels pending work.

## Advanced reporting

MAC and virtual identities are different kinds of records.
Summing both can count overlapping evidence twice.
Stored observation times are not a continuous availability log.

Reporting views still expose each linked MAC address as its own record. They do
not combine a [linked device](device-details.md#linked-device-history-and-tool-targets)'s
members the way Device Details and Activity do, so counting their rows counts
each member separately.

For reporting views, exact limits, timestamp rules, and safe joins, use the
[SQL reporting reference](https://github.com/iricigor/fingvibe/blob/main/docs/sql-reporting.md).
