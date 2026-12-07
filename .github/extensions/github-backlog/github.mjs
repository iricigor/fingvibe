import { execFile } from "node:child_process";
import { promisify } from "node:util";

export const projectUrl = "https://github.com/users/iricigor/projects/5/views/2";
const execute = promisify(execFile);
const query = `query($cursor:String) {
  user(login:"iricigor") {
    projectV2(number:5) {
      title
      view(number:2) {
        name filter layout
        fields(first:30) { nodes {
          ... on ProjectV2Field { name }
          ... on ProjectV2SingleSelectField { name }
          ... on ProjectV2IterationField { name }
        } }
        groupByFields(first:10) { nodes {
          ... on ProjectV2Field { name }
          ... on ProjectV2SingleSelectField { name }
        } }
        sortByFields(first:10) { totalCount }
      }
      items(first:100,after:$cursor) {
        pageInfo { hasNextPage endCursor }
        nodes {
          id isArchived
          fieldValues(first:30) { nodes {
            ... on ProjectV2ItemFieldSingleSelectValue {
              name field { ... on ProjectV2SingleSelectField { name } }
            }
            ... on ProjectV2ItemFieldPullRequestValue {
              pullRequests(first:20) {
                nodes { number title url state isDraft }
                pageInfo { hasNextPage }
              }
            }
          } }
          content {
            __typename
            ... on Issue {
              number title body url state
              repository { nameWithOwner }
              assignees(first:20) { nodes { login } pageInfo { hasNextPage } }
              labels(first:50) { nodes { name color } pageInfo { hasNextPage } }
              parent { id number title url }
              subIssuesSummary { total completed percentCompleted }
            }
            ... on PullRequest {
              number title body url state
              repository { nameWithOwner }
              assignees(first:20) { nodes { login } pageInfo { hasNextPage } }
              labels(first:50) { nodes { name color } pageInfo { hasNextPage } }
            }
          }
        }
      }
    }
  }
}`;
const epicQuery = `query($id:ID!,$cursor:String) {
  node(id:$id) {
    ... on Issue {
      subIssues(first:100,after:$cursor) {
        totalCount
        nodes { id url state status { name } }
        pageInfo { hasNextPage endCursor }
      }
    }
  }
}`;

async function runGh(cursor, epicId) {
    const args = ["api", "graphql", "--hostname", "github.com", "-f", `query=${epicId ? epicQuery : query}`];
    if (epicId) args.push("-f", `id=${epicId}`);
    if (cursor) args.push("-f", `cursor=${cursor}`);
    try {
        const { stdout } = await execute("gh", args, {
            windowsHide: true,
            timeout: 45000,
            maxBuffer: 16 * 1024 * 1024,
            env: { ...process.env, GH_PROMPT_DISABLED: "1" },
        });
        return JSON.parse(stdout);
    } catch (error) {
        // Do not forward process arguments or environment into the iframe.
        const detail = error.code === "ENOENT"
            ? "GitHub CLI (gh) is not installed."
            : String(error.stderr || error.message).trim();
        throw new Error(`Could not read the GitHub project. ${detail}`);
    }
}

async function loadEpicSummary(parent, run, projectStatuses) {
    const summary = { total: 0, done: 0, inProgress: 0 };
    const seen = new Set();
    const cursors = new Set();
    let cursor;
    do {
        const response = await run(cursor, parent.id);
        if (response.errors?.length) throw new Error(response.errors.map(e => e.message).join("; "));
        const children = response.data?.node?.subIssues;
        if (!children?.pageInfo || !Array.isArray(children.nodes)) {
            throw new Error(`Could not read all sub-issues for Epic #${parent.number}; no partial summary was published.`);
        }
        for (const child of children.nodes) {
            if (!child || seen.has(child.id)) {
                throw new Error(`Epic #${parent.number} has inaccessible or repeated sub-issues; no partial summary was published.`);
            }
            seen.add(child.id);
            summary.total++;
            const status = (projectStatuses.get(child.url) ?? child.status?.name ?? "").trim().toLowerCase();
            if (child.state === "CLOSED" || status === "done") summary.done++;
            else if (["in progress", "in review"].includes(status)) summary.inProgress++;
        }
        if (!children.pageInfo.hasNextPage) {
            if (summary.total !== children.totalCount) {
                throw new Error(`Epic #${parent.number} changed during loading or contains inaccessible sub-issues. Refresh again.`);
            }
            break;
        }
        cursor = children.pageInfo.endCursor;
        if (!cursor || cursors.has(cursor)) {
            throw new Error(`Epic #${parent.number} pagination did not advance; no partial summary was published.`);
        }
        cursors.add(cursor);
    } while (true);
    return summary;
}

export async function loadProject(run = runGh) {
    const items = [];
    const cursors = new Set();
    let cursor;
    let project;
    let unavailable = 0;
    let truncated = false;
    do {
        const response = await run(cursor);
        if (response.errors?.length) throw new Error(response.errors.map(e => e.message).join("; "));
        project = response.data?.user?.projectV2;
        if (!project?.view || !project.items?.pageInfo) {
            throw new Error("Project or view unavailable. Check gh authentication and read:project access.");
        }
        const view = project.view;
        if (view.filter.trim() !== "is:open" || view.layout !== "TABLE_LAYOUT" ||
            view.groupByFields.nodes.length !== 1 ||
            view.groupByFields.nodes[0].name !== "Parent issue" ||
            view.sortByFields.totalCount !== 0) {
            throw new Error("The saved view has changed. This canvas supports the is:open table grouped by Parent issue in project order.");
        }
        for (const item of project.items.nodes) {
            if (item.isArchived) continue;
            const content = item.content;
            if (!content || content.__typename === "RedactedProjectV2Item") {
                unavailable++;
                continue;
            }
            if (content.state !== "OPEN") continue;
            const values = item.fieldValues.nodes;
            const pulls = values.flatMap(v => v.pullRequests?.nodes ?? []);
            truncated ||= content.labels.pageInfo.hasNextPage || content.assignees.pageInfo.hasNextPage ||
                values.some(v => v.pullRequests?.pageInfo.hasNextPage);
            items.push({
                id: item.id,
                ...content,
                assignees: content.assignees.nodes.map(a => a.login),
                labels: content.labels.nodes,
                status: values.find(v => v.field?.name === "Status")?.name ?? "",
                pulls,
            });
        }
        if (!project.items.pageInfo.hasNextPage) break;
        cursor = project.items.pageInfo.endCursor;
        if (!cursor || cursors.has(cursor)) throw new Error("GitHub pagination did not advance; no partial result was published.");
        cursors.add(cursor);
    } while (true);
    const parents = new Map(items.filter(item => item.parent).map(item => [item.parent.id, { ...item.parent }]));
    const projectStatuses = new Map(items.map(item => [item.url, item.status]));
    for (const parent of parents.values()) parent.summary = await loadEpicSummary(parent, run, projectStatuses);
    for (const item of items) {
        if (item.parent) item.parent = parents.get(item.parent.id);
    }
    return {
        title: project.title,
        view: project.view.name,
        columns: project.view.fields.nodes.map(f => f.name),
        url: projectUrl,
        items,
        unavailable,
        truncated,
        updatedAt: new Date().toISOString(),
    };
}
