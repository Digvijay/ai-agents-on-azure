# 09. Agentic RAG

[Previous: Memory and context](../08-memory-context/README.md) | [Course home](../../README.md) | [Next: Foundry IQ](../10-foundry-iq/README.md)

**Time:** 90 minutes | **Runs on:** free local models; the Azure section needs a subscription | **You need:** lessons 04, 07 and 08

**After this lesson you can** explain how a model answers from your documents, build chunking, vector and
keyword search and citations yourself, let an agent search again when the first results are bad, check its
answers, and measure whether retrieval actually works.

## In plain words

Ask an archaeologist how old a piece of pottery is, and a good one does not answer from memory. They pull the
records of the trench where it was found, read what lay in the same layer, and answer from those notes, saying
which record each claim came from. If that trench tells them nothing, they check a neighbouring one, and after a
few tries they say honestly that there is no evidence. Two things can go wrong: they pull the wrong records, or
they read the right ones badly.

A language model needs the same help. It has never seen your documents, so your program finds the relevant
passages and hands them over with the question. That is **retrieval augmented generation**. When the model may
decide whether to look, judge what it found and try again, it becomes **agentic**.

## Words you will meet

| Word | Meaning |
|---|---|
| RAG (retrieval augmented generation) | Find relevant passages first, then answer from them |
| Retrieval | Finding the passages that are relevant to a question |
| Knowledge cutoff | The date after which a model knows nothing from training |
| Hallucination | A confident statement the model made up |
| Chunk | A piece of a document that is searched and cited on its own |
| Embedding | A list of numbers that captures what a text is about |
| Vector | A list of numbers that stands for the meaning of a text; similar texts have vectors pointing the same way |
| Cosine similarity | How close two vectors point, from 0 (unrelated) to 1 (same) |
| Index | A prepared store of chunks that can be searched quickly |
| BM25 | The classic keyword ranking formula |
| Hybrid search | Keyword and vector search combined |
| Reranker | A slower, more accurate model that re-orders the best results |
| Grounding | Basing an answer on text you supplied, not on the model's memory |
| Citation | Naming the source each claim came from |
| Ingestion | Getting documents into the search index |

## The problem

Customers say checkout is slow. An engineer asks your assistant: *"Should I restart it?"* The answer is written
down. Your runbook RB-101 says to roll back a bad deployment and **not** to restart first, because a restart
hides the symptom and it returns under load.

The model has never read your runbooks, and its knowledge stops at its cutoff. Without the runbook it can only
guess, and a confident guess is a hallucination. You cannot send every document with every question either
(lesson 08). So something has to **find the right passage** and put it in the request.

In Azure, the search half of this is [Foundry IQ](https://learn.microsoft.com/azure/foundry/agents/concepts/what-is-foundry-iq),
the new name of Azure AI Search, and Foundry Agent Service has a file search tool that does the whole pipeline
for uploaded files. This lesson builds the pieces by hand so you know what those services do, and lesson 10 uses
the service.

## The two halves of RAG

![The two halves of retrieval augmented generation: in steps A to D documents are chunked, embedded and indexed when they change; in steps 1 to 4 each question searches the index, sends the top chunks to the model and checks the citations.](images/rag-pipeline.png)

**Indexing** happens ahead of time, when documents change. **Answering** happens for every question. In
**classic** RAG your code always searches once and passes the results on. In **agentic** RAG the model also
decides whether to search, judges what came back and may try again. Both rest on the same parts.

## Ingestion: getting documents in

Our runbooks are tidy Markdown. Real sources are PDFs, slides, wiki pages and tables, and ingestion is where many
RAG systems fail quietly.

- **Parse for structure.** Extract headings, lists and tables, not just a stream of text. A table flattened into
  words loses which number belongs to which row.
- **Keep metadata with every chunk:** source document, version, date, and who may read it.
- **Refresh on change.** Re-index when documents change, on a schedule or on an event.
- **Delete what was deleted.** A retired runbook left in the index will be found, quoted and cited, correctly.

In Azure, [indexers](https://learn.microsoft.com/azure/search/search-howto-schedule-indexers) can run on a
schedule, [detect changed and deleted files](https://learn.microsoft.com/azure/search/search-how-to-index-azure-blob-changed-deleted)
with a deletion policy you configure, and call a
[document layout skill](https://learn.microsoft.com/azure/search/cognitive-search-skill-document-intelligence-layout)
that keeps the structure of documents.

## Chunking: decide what a "page" is

A **chunk** is the piece that gets searched, sent and cited. The runbooks have numbered steps, so each step
becomes a chunk, prefixed with the runbook id and title:

```text
[RB-101#1] RB-101 High latency or timeouts. Check recent deployments. A change in the last 24 hours
is the most likely cause.
```

The id reads "runbook RB-101, piece 1". Piece `#0` is the runbook's introduction (when it applies) and `#1`
onwards are its steps in order, so `RB-101#3` is step 3. The p95 latency you will see in the text is the
response time that 95% of requests stay under.

Is the prefix worth the extra words? Section 3 cuts the same four runbooks three ways and tests nine questions
with known answers. **hit@1** counts questions whose first result is from the right runbook. **MRR** (mean
reciprocal rank) gives 1 for first place, 0.5 for second and so on.

```text
whole runbooks       hit@1 8/9  MRR 0.94
steps without title  hit@1 6/9  MRR 0.83
steps with title     hit@1 8/9  MRR 0.94
```

A step on its own loses its subject: "Check recent deployments" no longer says it is about slowness. The title
fixes that. Whole runbooks score the same here, but you would cite a whole file and send far more text.

| Choice | Effect |
|---|---|
| Small chunks | Precise hits and citations, context can be lost |
| Large chunks | Keeps context, blurrier matches, more tokens |
| Split on structure (headings, steps) | Usually beats cutting every N characters |
| Overlap between chunks | Fewer ideas cut in half, more duplication |

## Embeddings: search by meaning

An **embedding model** turns a text into a vector so that texts about similar things point in similar
directions. The local model `qwen3-embedding-0.6b` produces 1,024 numbers per text. **Cosine similarity** measures
the angle between two vectors. With two numbers you can see it: (1, 0) and (1, 1) are 45 degrees apart, so their
similarity is 0.71. With 1,024 numbers the arithmetic is the same.

"Search" means: embed the question, compare it with every chunk vector, keep the best. Section 2 shows what these
numbers are good and bad at:

```text
0.660  'Our pages take seconds to respond' vs 'p95 latency is above 1000 ms'
0.274  'Our pages take seconds to respond' vs 'Rotate the certificate and keep the old one valid'
0.908  'The checkout service is healthy' vs 'The checkout service is not healthy'
0.942  'Restart the checkout service' vs 'Never restart the checkout service'
0.946  'RB-204' vs 'RB-415'
```

A paraphrase with no shared words scores high and an unrelated sentence low. But **opposites and different ids
look almost identical.** Similarity means "about the same thing", not "says the same thing".

## Keyword and hybrid search

**BM25** adds up a score for every query word found in a chunk: rare words count more, repeating a word helps
less each time, and long chunks do not win just for being long. It is good exactly where vectors are weak (ids,
error codes, names) and blind where they are strong.

**Hybrid search** runs both and merges the two ranked lists with **reciprocal rank fusion** (RRF). The two
scoring scales cannot be compared, so RRF uses positions: each list gives a chunk `1 / (60 + position)`, and the
sums are sorted. Section 4 asks the restart question of all three. The chunk we need is `RB-101#3`:

```text
keyword  top 3 ['RB-101#3', 'RB-204#2', 'RB-204#1']   the key step is at position 1
vector   top 3 ['RB-101#2', 'RB-204#0', 'RB-415#1']   the key step is at position 7
hybrid   top 3 ['RB-101#2', 'RB-101#3', 'RB-415#1']   the key step is at position 2
```

For `RB-101#3`, RRF computes `1/(60+1) + 1/(60+7) = 0.0313`, just behind `RB-101#2`, which was first by vector and
fifth by keyword: `1/(60+5) + 1/(60+1) = 0.0318`. Being good in both lists beats being excellent in one.

### Reranking, and why not send everything

A **reranker** reads the question and each candidate together and scores them more carefully than vector
similarity can. The usual design retrieves many candidates cheaply, reranks them, and sends only the best few to
the model. Azure's version is the [semantic ranker](https://learn.microsoft.com/azure/search/semantic-search-overview).

Sending many chunks "to be safe" (**over-retrieval**) costs tokens and can bury the right passage among
distractions (lesson 08). Measure whether each extra chunk helps.

## Classic RAG: answer from the sources, and cite them

The retrieved chunks go into an ordinary prompt:

```text
system: Answer in one or two sentences using only the sources. Put the source id in square
        brackets after each fact.
user:   Sources:
        [RB-101#2] RB-101 High latency or timeouts. Check database connection pool saturation. ...
        [RB-101#3] RB-101 High latency or timeouts. If a deployment caused it, roll back ...
        [RB-415#1] RB-415 Delayed notification emails. Check the depth of the outbound queue. ...

        Question: Checkout is slow, should I restart it?
```

**Grounding** means the answer comes from these sources, not the model's general knowledge. **Citations** make
that checkable: code collects the ids in the reply and confirms each was sent.

```python
cited = set(re.findall(r"RB-\d+#\d+", text))
unknown = cited - set(chunk_ids)   # ids the model made up
```

### Retrieval decides what the model can say

Section 5 answers the restart question twice, changing only the search method:

```text
--- vector only: sources ['RB-101#2', 'RB-204#0', 'RB-415#1']
Yes, restarting may help as it drops in-flight requests [RB-204#0].
citations ok: ['RB-204#0']

--- hybrid: sources ['RB-101#2', 'RB-101#3', 'RB-415#1']
No, do not restart it [RB-415#1].
citations ok: ['RB-415#1']
```

![Two runs of the restart question: with vector search the key runbook step is not sent and the model advises a restart; with hybrid search it is sent and the model says not to restart but cites the wrong chunk; both pass the citation check.](images/retrieval-decides.png)

Read this slowly; it contains much of what goes wrong with RAG.

- The first answer advises the opposite of the runbook. The model was never shown the step that forbids it, and
  built an answer from a sentence that only says restarts drop requests.
- The second answer is right and its citation is wrong: `RB-415#1` is about the email queue.
- **Both passed the citation check.** It proves an id exists, not that the source says what the sentence says.

## When there is no answer

Vector search always returns a best match. Can a score threshold reject weak ones? Section 6:

```text
0.749  answerable   The mail queue keeps growing
0.673  answerable   Our pages take seconds to respond
0.616  answerable   Signature validation fails for partners
0.635  NOT in docs  How do I add a new user to the identity service?
0.518  NOT in docs  How do I reset a customer's password?
0.331  NOT in docs  What is the capital of France?
```

A question the runbooks cannot answer (0.635) scores higher than one they can (0.616). A threshold removes
nonsense, not near misses. Classic RAG then leaves the model to notice, as it did for the password question:
*"... it does not provide information on how to reset a customer's password directly"*, after two sentences about
restarts nobody asked for. You want a designed path instead of hoping.

## Agentic RAG: the model decides, within limits

![The agentic retrieval loop in numbered steps: a question, deciding whether to search, searching or answering directly, grading the results, then answering with citations, reformulating and searching again, or saying the answer was not found once attempts run out.](images/agentic-loop.png)

### Part 1: search or not

Search becomes a tool (lesson 04). Section 7:

```text
'Hi there!'                              -> answered without searching
'Who has to approve a restart?'          -> answered without searching
'Our pages take seconds to respond.'     -> ['{"query":"latency restart certificate delayed email"}']
```

The second line is a failure: that is exactly what the runbooks are for. If your agent exists to answer from
documents, **force the first search** with `tool_choice`, a request setting that makes the model call a named
tool, and let the model decide only about follow-ups.

### Part 2: judge, reformulate, give up honestly

```python
for attempt in range(1, max_searches + 1):
    tried.append(query)
    hits = hybrid_search(query)
    useful = [c for c in hits if is_useful(question, c)]      # one small yes/no call each
    if useful:
        return answer(question, useful)
    query = rewrite(question, tried)                           # a different wording
    if query in tried:
        break
return "I could not find this in the runbooks. Please ask the service owner."
```

On the password question it searched three times with different wording, judged nothing useful and replied
*"I could not find this in the runbooks. Please ask the service owner."* On *"Clients report TLS errors. What
should we check?"* it accepted all three results, including a chunk about database pools, and answered *"Check the
certificate expiry date [RB-310#0]"*. The advice is right; `RB-310#0` only says when the runbook applies, and the
expiry date is in `RB-310#1`.

### Grade your grader

The loop is only as good as `is_useful`, so test it like any classifier. Section 9 labels ten question and chunk
pairs:

```text
grader correct on 6 of 10
  wrongly rejected RB-415#2 for 'The mail queue keeps growing'
  wrongly accepted RB-101#2 for 'Clients report TLS errors. What should we check?'
  wrongly accepted RB-101#1 for 'Order confirmations arrive hours late'
  wrongly accepted RB-204#0 for 'Who has to approve a restart?'
```

With this small model the grader says yes too easily. The design still guarantees **a bounded number of searches
and an explicit "I do not know" exit**. It does not guarantee a correct answer.

## Harder questions

Some questions need more than one good search.

**Multi-hop.** The answer needs a second search built from the first result. "Who must approve restarting the
service that was deployed last night?" needs the deployment record first (which service), then the restart rule
for it. An agent can do this by looping; a single query cannot, because the second query does not exist yet.

**Routing.** Different questions belong to different sources: runbooks, tickets, deployment history, the web. Give
each its own search tool with a clear description and let the model choose, or route with code when the choice is
obvious. Foundry IQ's [agentic retrieval](https://learn.microsoft.com/azure/search/agentic-retrieval-overview)
can plan subqueries and select sources as a service.

## Relevant passages can still mislead

Every passage can be on topic and the answer still wrong to act on. Our own runs show two ways.

**Half of the answer was never retrieved.** For the restart question, hybrid search sent `RB-101#2`, `RB-101#3`
and `RB-415#1`. The rule that a restart needs approval, `RB-204#1`, was not among them, so no answer built from
those sources could mention approval. Keyword search alone had `RB-204#1` in its top three; fusion pushed it
out. When you know a question has two parts, search for each, or let code require the second source: here, any
answer about restarting also gets RB-204.

**Two sources disagreed and the answer did not say so.** In the next section on security, the model is handed the
real approval rule and a planted one saying the opposite. It answered from the real one without mentioning a
conflict. It could as easily have picked the other. Settle conflicts before retrieval (one owner per topic,
dates, approved sources only), and ask the model to report disagreement, then test that it does.

## Check the finished answer

A citation check cannot tell whether a source supports a claim, so ask. After answering, a second call checks each
claim against the chunk it cites. Section 11 does this for six claims with known truth:

```text
RB-415#1  No, do not restart it.                                     supported? no
RB-101#3  No, do not restart it.                                     supported? yes
RB-204#0  Yes, restarting may help as it drops in-flight requests.   supported? yes   <- wrong
RB-310#0  Check the certificate expiry date.                         supported? yes   <- wrong
RB-310#1  Check the certificate expiry date.                         supported? yes
RB-204#1  The on-call engineer must approve a restart.               supported? yes
checker correct on 4 of 6
```

It caught the email queue citation and accepted two claims their sources do not state. So a checker lowers risk
and does not remove it. For important answers, also check against a second source, show the cited text to the
user, or require a person. In Foundry, [RAG evaluators](https://learn.microsoft.com/azure/foundry/concepts/evaluation-evaluators/rag-evaluators)
score groundedness. The older Content Safety groundedness detection API
[retires on 30 April 2027](https://learn.microsoft.com/azure/ai-services/content-safety/quickstart-groundedness),
so do not build new work on it.

## What does the loop cost?

Section 10 counts model calls for the same two questions, both ways. Seconds were measured on a busy shared CPU
and will differ on yours.

| Question | Classic | Agentic |
|---|---|---|
| TLS errors (answerable) | 1 call, 141 input tokens, 12 s | 4 calls, 365 input tokens, 20 s |
| Password reset (not in the runbooks) | 1 call, 136 input tokens, 18 s | 12 calls, 910 input tokens, 42 s |

The loop costs most when there is no answer, because it uses every attempt. Start with classic RAG, and use the
loop where your evaluation shows classic fails often enough to pay for it.

## Security: retrieved text is data from strangers

**Untrusted content.** A document can contain instructions aimed at your agent. Section 12 adds a fake chunk
saying restarts no longer need approval. In our run the model still answered that approval is required; another
wording or model may not resist. Limit who can write to the index, and never let an answer authorise an action
(lesson 19).

**Permissions.** Filter **before** ranking, using groups from the signed-in user's token, never from the question
or the model. Section 13:

```text
['operations'] -> ['RB-204#1', 'RB-204#0', 'RB-204#3']
['support'] -> ['RB-101#4', 'RB-415#2', 'RB-415#0']
```

The support user never receives the restart runbook, although it is the best match. The model cannot leak what it
never received.

## Evaluate retrieval first

If the right chunk is not retrieved, no prompt can fix the answer. Keep labelled questions with their expected
source and rerun them when you change chunking, the embedding model or search settings:

```text
keyword  hit@1 7/9  MRR 0.83
vector   hit@1 8/9  MRR 0.94
hybrid   hit@1 8/9  MRR 0.89
```

Hybrid rescued the restart question, yet it does not win this table: a weak keyword ranking can drag a good vector
result down. Measure on your data. Then evaluate the answers too: grounded, relevant, and refusing when there is
no answer. Lesson 17 covers building evaluations.

## On Azure

### Foundry IQ hybrid query

The service keeps the index, runs keyword and vector search, fuses them with
[RRF](https://learn.microsoft.com/azure/search/hybrid-search-ranking) and can rerank with the semantic ranker. A
[hybrid query](https://learn.microsoft.com/azure/search/hybrid-search-how-to-query) with a
[security filter](https://learn.microsoft.com/azure/search/search-security-trimming-for-azure-search):

```python
client = SearchClient(endpoint, "runbooks", DefaultAzureCredential())
results = client.search(
    search_text=question,                                             # keyword part
    vector_queries=[VectorizedQuery(vector=embed([question])[0],      # vector part
                                    k_nearest_neighbors=50, fields="content_vector")],
    filter="group_ids/any(g:search.in(g, 'operations'))",             # from the user's token
    query_type="semantic", semantic_configuration_name="default",     # semantic reranking
    top=3,
)
```

The filter is written in OData, a query syntax for filtering. It reads: keep documents where any value in
`group_ids` [is in this list](https://learn.microsoft.com/azure/search/search-query-odata-search-in-function). The
index needs matching fields and a semantic configuration. For chunk sizes, see the
[chunking guide](https://learn.microsoft.com/azure/search/vector-search-how-to-chunk-documents).

### File search in Foundry Agent Service

To have an agent answer from some files, the
[file search tool](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/file-search) parses, chunks,
embeds and searches them for you:

```python
openai = project.get_openai_client()
store = openai.vector_stores.create(name="runbooks")
with open("RB-101-high-latency.md", "rb") as file:
    openai.vector_stores.files.upload_and_poll(vector_store_id=store.id, file=file)
definition = PromptAgentDefinition(
    model="<deployment>", instructions="Answer from the runbooks and cite them.",
    tools=[FileSearchTool(vector_store_ids=[store.id])],
)
```

Its documented defaults are 800-token chunks with 400 tokens of overlap, very different from our one-step chunks.
Check what a managed service does before assuming it suits your documents.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| Right topic, wrong advice | The key passage was not retrieved | Hybrid search, more candidates, rerank, test set |
| Citations look fine but do not support the claim | Only ids are checked | Check claims against sources; show the text |
| Answers quote a retired procedure | Deletions never reached the index | Deletion detection and dated chunks |
| Confident answer to a question with no answer | A best match always exists | An explicit "not found" path and unanswerable tests |
| The agent skips searching | The model decides too freely | Force the first search |
| Slow, expensive answers | A loop with many grading calls | Cap attempts; use classic where it is enough |

## The desk so far

The desk agent can now answer from the runbooks, cite them, try again and admit when they are silent. Its search
still lives in a Python dictionary with no scale or real permissions: lesson 10 moves it to Foundry IQ.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells (several minutes on CPU; embedding and grading
are many small calls). Watch for:

1. Section 3: which questions does each chunking miss?
2. Section 5: open each cited chunk. Does it say what the answer says?
3. Section 11: can a better checker prompt catch the two wrong claims?

**.NET:** the same pipeline with `IEmbeddingGenerator` and `IChatClient`:

```bash
cd lessons/09-agentic-rag
dotnet run app.cs
```

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Long context instead of retrieval | No index to build | Cost on every call, weaker citations, a size limit |
| Vector index | Matches paraphrases | Something to build, refresh and secure |
| Semantic reranking | Better ordering | Extra latency and cost |
| Agentic loop | Recovers from bad first results | More calls, variable latency, a judge that errs |
| Managed file search | Little code | Less control over chunking and ranking |

Stale or wrong documents produce well-cited wrong answers. Someone has to own the content.

## Check yourself

**1. A step chunk says only "Check recent deployments". Why is that a problem, and what helps?**

<details>
<summary>Answer</summary>

On its own it has no subject, so questions about slowness may not match it. Adding the runbook id and title to
each chunk raised first-place hits from 6 of 9 to 8 of 9.

</details>

**2. A colleague says embeddings "understand" negation. What do you show them?**

<details>
<summary>Answer</summary>

"Restart the checkout service" and "Never restart the checkout service" scored 0.942. Embeddings capture topic far
better than polarity or exact ids, one reason to add keyword search and let the model read the text.

</details>

**3. A reply ends with [RB-415#1] and your citation check passes. What is proven?**

<details>
<summary>Answer</summary>

Only that `RB-415#1` was among the sources sent. It may not support the sentence, as in the restart example.
Support must be checked separately, and that checker can err too.

</details>

**4. Which question would a single search answer badly, however good the index?**

<details>
<summary>Answer</summary>

A multi-hop one, such as who approves a restart of last night's deployed service: the second search depends on the
result of the first.

</details>

**5. Where do you apply document permissions?**

<details>
<summary>Answer</summary>

In the search query itself, before ranking, with identities from sign-in. A prompt instruction is not a control,
because the model would already have the text.

</details>

## Key points

- RAG finds passages and asks the model to answer from them.
- Ingestion, chunking and search each change results; measure them.
- Embeddings match topics, keywords match strings, hybrid uses both.
- A valid citation is not a supported claim.
- Agentic loops cost more, most when there is no answer. Bound them.
- Filter by permission before retrieval.

## Read more

- [RAG in Foundry IQ (Azure AI Search)](https://learn.microsoft.com/azure/search/retrieval-augmented-generation-overview)
- [Hybrid search](https://learn.microsoft.com/azure/search/hybrid-search-overview)
- [Agentic retrieval](https://learn.microsoft.com/azure/search/agentic-retrieval-overview)
- [File search tool for agents](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/file-search)
- [RAG evaluators](https://learn.microsoft.com/azure/foundry/concepts/evaluation-evaluators/rag-evaluators)
