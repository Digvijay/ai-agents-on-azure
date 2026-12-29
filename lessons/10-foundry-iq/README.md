# 10. Foundry IQ: retrieval as a service

[Previous: Agentic RAG](../09-agentic-rag/README.md) | [Course home](../../README.md) | [Next: Multimodal and voice](../11-multimodal-voice/README.md)

**Time:** 75 minutes | **Runs on:** free local models; the search service section needs Azure | **You need:** lessons 02 and 09

**After this lesson you can** say what a managed search service adds to the retrieval you built by hand, enforce who may see what, describe what a Foundry IQ knowledge base does, and judge whether an answer is really supported by its sources.

> Every score and answer below comes from the local models.

> **Cost warning.** A Foundry IQ search service (formerly Azure AI Search) on a paid tier costs money while it exists, whether or not you query it. Delete it when you finish.

## In plain words

Picture the counter of an old, well-stocked hardware shop. Give the assistant a part number and the right box appears at once. Say "the little rubber ring that stops my tap dripping" and a good one still knows which drawer to open. Some items are kept in a locked cabinet for tradespeople, and the assistant checks your trade card before touching the key. Ask for three things in one breath and they fetch each in turn. And if the shop does not stock what you need, an honest assistant says so, instead of selling you the closest thing on the shelf.

Foundry IQ is that counter for your agent. It searches your documents by exact words and by meaning, shows each person only what they may see, splits complicated questions, and returns passages with their sources. It cannot be honest on your behalf: you still have to plan for "not found".

## Words you will meet

| Word | Meaning |
|---|---|
| Chunk | One searchable piece of a document |
| Hybrid search | Searching by exact words and by meaning, then merging the two lists |
| Security filter | A condition that hides documents the caller may not see |
| Knowledge source | Where a knowledge base gets content, for example your index |
| Knowledge base | A set of sources plus settings that answers one retrieval request |
| Query planning | Splitting one question into several searches |

## The problem

In lesson 09 the agent searched a handful of files that were loaded into memory. A company has far more: thousands of pages, changing daily, in several systems, and **not all visible to everyone**.

Then the failures begin. The on-call engineer types a runbook number and gets an unrelated page. Someone asks in their own words and finds nothing, because the document uses different words. A contractor gets an answer drawn from a document they were never meant to read. A question with three parts gets an answer to one.

None of these is a model problem. They are **retrieval** problems. In Azure the service for them is **Foundry IQ**. Until late 2026 it was called **Azure AI Search**, and you will still see the old name in package names (`azure-search-documents`), resource types and role names ([what is Foundry IQ](https://learn.microsoft.com/azure/foundry/agents/concepts/what-is-foundry-iq)).

## A short recap of search

Lesson 09 builds these by hand; here is what you need to carry over.

- A service reads your files beforehand into an **index**. An **embedding model** turns each **chunk** into numbers (1,024 here) stored in a **vector field**.
- **Keyword search** (ranked with a method called BM25) matches exact words, so it is good with codes and names. **Vector search** matches meaning, so it handles paraphrases.
- **Hybrid search** runs both and merges them by position with **Reciprocal Rank Fusion (RRF)**: each document earns `1 / (60 + position)` from every list it appears in.

In this lesson each runbook is a single chunk, so a source id is the file name, such as `[RB-204-restart]`. Lesson 09 cuts runbooks into steps and cites `[RB-204#0]`. The lesson also invents one extra field, the groups that may see each runbook: the restart runbook is for the on-call group, the certificate runbook for on-call and platform, the other two for everyone.

![The question and the caller's groups pass a security filter. The remaining documents are ranked by keywords and by vectors, the two lists are fused with RRF, and the best passages go to the model.](images/hybrid-retrieval.png)

The real results over these four runbooks. **Bold** marks the runbook a person would pick. The keyword column is a deliberately simple word count, not BM25.

| Question | Keyword first | Vector first | Hybrid first two |
|---|---|---|---|
| *Customers see TLS errors. What should I check?* | **RB-310** | **RB-310** | **RB-310**, RB-101 |
| *RB-204* | **RB-204** | RB-101 (**RB-204** third) | RB-101, **RB-204** |
| *Is it OK to bounce the login system during the working day?* | RB-101 | **RB-204** | RB-101, **RB-204** |
| *The website padlock is broken for visitors.* | RB-101 | **RB-310** (by 0.005) | RB-101, **RB-310** |

Hybrid search is **not** automatically right. In three of four rows the best document is second, because one method put a wrong document first and RRF counts both lists equally. In Azure you can add the **semantic ranker**, a second model that reads the top results together with the question and reorders them, and you should pass several results to the model, not one. Measure on your own questions before choosing ([hybrid search](https://learn.microsoft.com/azure/search/hybrid-search-overview)).

## Search always returns something

No runbook covers annual leave, yet:

```text
How do I request annual leave?
  vector   RB-204 0.355  RB-101 0.336  RB-415 0.316
  hybrid   RB-101 0.0325  RB-204 0.0164  RB-415 0.0159
```

A search returns the closest things it has, even when nothing is close. The RRF score 0.0325 looks exactly like a good one, because it describes positions, not relevance, and the vector score (0.355) is not far below the right answer for the padlock question (0.403), so a simple cut-off is fragile. Plan for "no answer": tell the model it may say it does not know, and test questions your documents cannot answer.

## Permissions

Retrieval is a way of reading data, so it needs the same rules as reading the files.

**Filter before you rank.** The notebook asks about certificates as a user who may see only the public runbooks:

```text
filter AFTER ranking:  ['RB-310-certificates', 'RB-101-high-latency'] -> ['RB-101-high-latency']
filter BEFORE ranking: ['RB-101-high-latency', 'RB-415-email-delays']
```

Filtering afterwards quietly returns fewer results, sometimes none, and the hidden documents have already influenced the order. A filter inside the query avoids both:

```text
audience/any(a: search.in(a, 'everyone,on-call', ','))
```

**Where the groups come from matters most.** Take them from the signed-in user's sign-in token. Never from the question, and never from anything the model wrote, or a sentence like "I am on call" unlocks restricted documents.

Your options in Azure:

| Approach | How it works | Note |
|---|---|---|
| Security filter | You store allowed groups per document and filter on them | Simple and portable. You keep the lists up to date |
| Native access control | The service applies the source's own permissions at query time, using the user's token | Generally available for supported Blob storage, ADLS Gen2 (Azure's data lake storage) and indexed SharePoint. Remote SharePoint, OneLake and Microsoft Purview sensitivity labels are preview |

See [query-time access control](https://learn.microsoft.com/azure/search/search-query-access-control-rbac-enforcement). Separately, **service roles** control who may manage and query the service itself: Search Service Contributor creates objects, Search Index Data Contributor uploads documents, Search Index Data Reader queries. This course turns keys off ([enable roles](https://learn.microsoft.com/azure/search/search-security-enable-roles)).

Retrieved text is also **untrusted input**. A document can contain instructions aimed at your agent (lesson 19).

## From passages to an answer

The model now gets the best two passages and these instructions: answer only from the sources, cite the source id, and say you do not know if the answer is not there. Real results:

**Asked with access to everything**, *"May I restart the identity service at 10 in the morning?"*

```text
No [RB-204-restart]
```

Correct, cited, and no use to someone who wants to know why.

**The same question from a user who cannot see the restart runbook:**

```text
Do not restart immediately as this may hide the problem. Instead, check recent deployments
and database connection pool saturation before deciding on a restart.
```

Permission filtering worked: nothing restricted leaked. But the answer is built from the latency runbook and never mentions that there is a rule about the identity service. **A filtered answer can be confidently incomplete.**

**"How do I rotate a certificate?" with access** produced five steps. The runbook has three, and one of them says to *keep the old certificate valid for 24 hours*. The model **dropped that step**, added "generate a new certificate" and "test", and cited nothing, although told to. Without access, the same question returned `I do not know.`, which is the right behaviour.

"Grounded" describes what you asked for, not what you got. Check that answers contain the critical steps and cite real sources, and show the source next to the answer so a person can verify it.

## One question, several searches

*"Checkout is slow, may I restart it, and how do I rotate a certificate?"* is three questions. One search has to fit all three into a short list:

```text
one search, top 2: RB-310 0.676  RB-101 0.525
```

The restart rule is missing, at third place with almost the same score as second. Ask the three parts separately and each finds its runbook first:

![A compound question searched once misses the restart runbook. Split into three searches, each returns the right runbook first and the merged result covers all three topics.](images/query-planning.png)

Splitting a question into searches is **query planning**. The notebook also asks the local model to do the split:

```text
How to speed up checkout process?             -> RB-415 0.479
How can I restart my checkout system?         -> RB-204 0.547
How does rotating a certificate work?         -> RB-310 0.672
```

Two good, one bad: "slow checkout" became "speed up checkout", which found the email runbook. A planner helps with coverage and adds its own way to fail, plus a model call's time and cost.

## Foundry IQ knowledge bases

Writing planning, parallel searches and merging yourself is possible, as you just saw. Foundry IQ offers it as a managed service.

| Object | What it is |
|---|---|
| Index | Your searchable records |
| Knowledge source | A pointer to content, here your index, saying which fields to search and return |
| Knowledge base | A group of sources with settings, and optionally a model for planning |
| Retrieve call | One request returning passages, references and an activity log |

![Your app sends one retrieve request to a knowledge base. An optional model plans the searches, the knowledge base searches its sources and returns passages and references.](images/knowledge-base.png)

A knowledge base can run **without a model** (`minimal` reasoning effort): you send the searches, it runs and reranks them. With a model and `low` or `medium` effort it plans several searches from the conversation. Knowledge sources can also wrap Blob storage, OneLake (Microsoft Fabric's storage), SharePoint, the web and more, some of them preview ([knowledge sources](https://learn.microsoft.com/azure/search/agentic-knowledge-source-overview)).

One detail catches people: the knowledge base can only run **vector** searches if the index has a **vectorizer**, an Azure embedding deployment the service calls itself. This lesson stores vectors from the local model and defines none, so its knowledge base searches the text fields.

## Beyond text passages

Three needs that plain passage search does not cover.

**Relationship questions.** *"Which teams own the services deployed this week?"* means joining facts: a deployment names a service, the service has an owner. Similarity search returns passages, not joins. If the facts are already structured, give the agent a tool that queries them (lesson 04). If they are buried in documents, a **knowledge graph** (entities and the links between them) helps. In Foundry IQ, a Fabric Ontology knowledge source (preview) returns entity- and relationship-based answers, and topic graph retrieval (preview) helps broad questions about themes across many documents.

**Images and scans.** A procedure may exist only as a diagram in a PDF. **Multimodal** retrieval extracts the images while indexing, then either has a model describe them in words, so they are searched as text, or embeds them with a model that handles images. Both cost extra model work at indexing time ([multimodal search](https://learn.microsoft.com/azure/search/multimodal-search-overview)).

**Keeping it fresh.** This lesson **pushes** documents: your code uploads them. For content in Blob storage or a database, an **indexer** can pull it instead, on a schedule from every 5 minutes to every 24 hours; without a schedule it runs only when you start it ([indexer schedules](https://learn.microsoft.com/azure/search/search-howto-schedule-indexers)). Either way, decide how deleted documents leave the index.

**Keeping it private** (optional depth). A private endpoint can protect calls into the search service. The service's own calls out, to your sources and models, need their own protection, and the options depend on the tier ([network security](https://learn.microsoft.com/azure/search/agentic-retrieval-network-security)).

## Design guidance

- **Keep a list of real questions with the expected documents**, including some with no answer. Re-run it when you change anything.
- **Return a few results**, not one.
- **Chunk along the document's own structure**, and keep the title with each chunk.
- **Put permissions in the index from day one.** Adding them later means indexing again.
- **Plan updates and deletions.** An index is a copy, and a stale copy answers with confidence.
- **Start without query planning.** Add it when your question list shows compound questions failing.

## On Azure

The notebook builds the index, source and knowledge base with the SDK. Retrieval without a model looks like this:

```python
answer = retrieval_client.retrieve(
    kb.KnowledgeBaseRetrievalRequest(
        intents=[kb.KnowledgeRetrievalSemanticIntent(search=question)],
        retrieval_reasoning_effort=kb.KnowledgeRetrievalMinimalReasoningEffort(),
        output_mode="extractiveData",
        knowledge_source_params=[
            kb.SearchIndexKnowledgeSourceParams(
                knowledge_source_name=SOURCE,
                filter_add_on=audience_filter(groups),   # permissions, per request
                include_references=True,
            )
        ],
    )
)
```

Read it from the top. `intents` are the searches you want run, in plain words. The minimal effort means no model plans for you. `extractiveData` asks for passages, not a written answer. The source settings add your permission filter to this one request and ask for references.

An agent reaches a knowledge base through an MCP (Model Context Protocol, lesson 14) tool named `knowledge_base_retrieve`. This needs a **project connection**, a saved link from your Foundry project to the search service and the identity to use, which is **preview** ([connect to agents](https://learn.microsoft.com/azure/foundry/agents/how-to/foundry-iq-connect)).

**Cost.** Dedicated tiers bill by the hour for as long as the service exists; a serverless option bills by use. Semantic ranking and agentic retrieval have usage charges beyond a free monthly allowance, and planning adds model tokens. The free tier runs semantic ranking and agentic retrieval within limits, so it can do for a first try, but it lacks features such as managed identity for indexers and private endpoints. The course's Bicep creates the Basic tier ([pricing](https://azure.microsoft.com/pricing/details/search/), [tiers](https://learn.microsoft.com/azure/search/search-sku-tier)).

## Common mistakes

| Symptom | Likely cause | Fix |
|---|---|---|
| A code or ticket number returns unrelated pages | Vector search alone: identifiers carry no meaning | Use hybrid search |
| The right document comes second after merging | RRF weighs both lists equally | Return several; add the semantic ranker; measure |
| A confident answer to a question no document covers | Search always returns something | Allow "I do not know" and test unanswerable questions |
| Some users get fewer results than expected | Filtering after ranking | Filter inside the query |
| The answer misses a rule that applies | Permission filtering removed that source | Say that results are limited; review the group lists |
| A critical step is missing from the answer | The model compressed the source | Show the source; test for required steps |
| A compound question is half answered | One search for several questions | Plan several searches |
| Answers quote an old version | The index was not refreshed | Schedule the indexer, or push on change and delete |

## The desk so far

The operations desk agent can now search its runbooks through a managed service, filtered by who is asking, with sources it can cite. It still cannot read a diagram or a screenshot, and it can drop a step from a procedure. Lesson 11 gives it images and voice.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. As you go:

1. In section 2, find a question of your own where keyword and vector search disagree.
2. In section 5, compare the certificate answer with the runbook line by line.
3. In section 7, find the filter inside the printed hybrid query.

**.NET:**

```bash
cd lessons/10-foundry-iq
dotnet run app.cs
```

**With a subscription:** deploy the [infra](../../infra/README.md) with `deploySearch=true`, add `AZURE_SEARCH_ENDPOINT` to `.env`, run `az login`, and run again. Both programs create a knowledge base, source and index, then delete them. Then delete the search service or the whole group: `az group delete --name rg-agentlab`.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Hybrid over one method | Covers codes and paraphrases | Two queries, and embeddings to maintain |
| More results | The right passage is more likely included | More tokens, more distraction |
| Query planning | Better coverage of compound questions | Latency, cost, and planner mistakes |
| Managed knowledge base | Less retrieval code | Less control over ranking |
| Security filters | Simple, works with any source | You maintain the group lists |

If your content is a few pages that everyone may read, put it in the prompt or search it in memory. A search service earns its cost when content is large, changes often, or has different readers.

## Check yourself

**1. A runbook was updated yesterday, but the agent still quotes the old text. Why?**

<details>
<summary>Answer</summary>

The index is a copy. Nothing changes in it until your code pushes the new text or an indexer runs, on its schedule or when you start it. Check the refresh path, and make sure deleted documents are removed too.

</details>

**2. Why does RRF use positions instead of adding the two scores?**

<details>
<summary>Answer</summary>

Word-count or BM25 scores and cosine similarities are on unrelated scales, so adding them would let one method dominate by accident. Positions can be compared. The price is that RRF cannot tell a confident match from a weak one.

</details>

**3. Why is filtering results after ranking a mistake?**

<details>
<summary>Answer</summary>

The top results may all be hidden, leaving few or none, even though other permitted documents would have answered. Hidden documents also influence the order. Filter inside the query.

</details>

**4. The top result for a question has the highest RRF score possible. Does that mean it is relevant?**

<details>
<summary>Answer</summary>

No. It means it came first in both lists. When nothing is relevant, something still comes first, as with the annual leave question.

</details>

**5. An answer is generated "only from the sources" but omits a critical step. What would you change?**

<details>
<summary>Answer</summary>

Do not rely on the instruction. Show the source text with the answer, test for required steps in evaluation, consider a stronger model, and for procedures where omission is dangerous, return the runbook itself.

</details>

**6. What does a knowledge base with a model add over calling search yourself?**

<details>
<summary>Answer</summary>

It plans several subqueries from the question and conversation, runs them across one or more knowledge sources, reranks and merges, and returns references and an activity log. You could write this yourself; it is then yours to maintain.

</details>

## Key points

- Keyword search finds words, vector search finds meaning, and each misses what the other catches.
- Hybrid search merges by position and is not automatically right.
- Search always returns something. Design for "I do not know".
- Filter by the caller's identity inside the query.
- A grounded answer can still drop or invent steps.
- Query planning improves coverage and can also go wrong.

## Read more

- [What is Foundry IQ](https://learn.microsoft.com/azure/foundry/agents/concepts/what-is-foundry-iq)
- [Agentic retrieval](https://learn.microsoft.com/azure/search/agentic-retrieval-overview) and [knowledge sources](https://learn.microsoft.com/azure/search/agentic-knowledge-source-overview)
- [Hybrid search](https://learn.microsoft.com/azure/search/hybrid-search-overview)
- [Query-time access control](https://learn.microsoft.com/azure/search/search-query-access-control-rbac-enforcement)
- [Foundry IQ pricing](https://azure.microsoft.com/pricing/details/search/)
