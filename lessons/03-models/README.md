# 03. Models

[Previous: Foundry projects and models](../02-foundry-projects-models/README.md) | [Course home](../../README.md) | [Next: Tools and function calling](../04-tools/README.md)

**Time:** 75 to 90 minutes | **Runs on:** free local model; the Azure parts need a subscription | **You need:** lessons 01 and 02

**After this lesson you can** explain what a model does with your request, name its limits and how to work round them, write instructions that hold up, predict cost and speed, and choose a model with evidence.

## In plain words

You know the predictive text on a phone, the row of words it offers as you type. Imagine one that has learned from a vast amount of writing, and that you let carry on by itself: it picks a word, adds it, looks over the whole message and picks again, until the message is finished.

It works only from what is in front of it, plus patterns it learned before a certain date. Usually the result reads well. Sometimes a likely word is simply wrong, and it arrives with the same confidence as the right ones. Ask it to finish *"The owner of the payments service is"* and it will offer a name, whether or not that person exists.

You get good results by putting the right facts and clear instructions into the message, and by checking what comes out.

## Words you will meet

| Word | Meaning |
|---|---|
| Token | A small piece of text a model reads or writes |
| Context | Everything the model is given in one request (lesson 15 also uses the word for an id that groups tasks) |
| Context window | The most tokens one request can hold, input and output together |
| Sampling | Choosing the next token at random from the likely ones (lesson 18 uses it for keeping only some traces) |
| Role | Who a message comes from: `system`, `user`, `assistant` or `tool` |
| Temperature, `top_p` | Settings for how freely the next token is chosen |
| Hallucination | A made-up answer stated as fact |
| Knowledge cutoff | The date after which the model saw nothing in training |
| Few-shot | Examples of question and answer placed in the prompt |
| Chain of thought | Working written out step by step before the answer |
| Reasoning model | A model that spends hidden tokens thinking before it replies |
| Fine-tuning | Further training that changes the model's weights (its internal numbers) |

## The problem

The operations assistant works well in a demo. Then people use it for real. Long conversations get slower and more expensive. One reply stops mid-sentence. It names an engineer who does not exist. A percentage in a capacity report is ten times too big, and it is wrong every time.

None of these is a bug in your code. Each follows from how a language model works, and once you know the mechanism you can predict them.

## How a model answers

In Azure, you call a **model deployment** in [Foundry Models](https://learn.microsoft.com/azure/foundry/concepts/foundry-models-overview), set up in lesson 02. In this course you can also call a small model on your own machine with [Foundry Local](https://learn.microsoft.com/azure/foundry-local/what-is-foundry-local). The mechanics are the same.

![How a model answers: messages become tokens, the model scores possible next tokens, one is picked, and the loop repeats until the reply ends or hits the output limit](images/token-loop.png)

### Messages and roles

You send a list of **messages**, each with a role:

```python
messages = [
    {"role": "system", "content": "You help engineers who run web services."},
    {"role": "user", "content": "Our checkout API is slow. What should I check first?"},
]
```

`system` sets the rules for the whole conversation, `user` is the person or your program asking, `assistant` is the model's earlier replies, and `tool` carries the result of a function the model asked you to run (lesson 04). Newer reasoning models also accept `developer`, which works like `system`; do not send both. There are two HTTP interfaces for sending messages, Chat Completions and Responses, compared [below](#on-azure).

## Tokens

A model does not read letters or words. It reads **tokens**: a short word, part of a longer one, or punctuation. (These have nothing to do with the sign-in tokens of lesson 02.) In English a token averages about three quarters of a word, but it varies a lot.

The notebook measures it. It sends one letter to find the fixed overhead the server adds around your text, about 30 tokens here, and subtracts it:

| Text | Characters | Tokens |
|---|---|---|
| An English sentence | 79 | 14 |
| The same sentence in German | 81 | 22 |
| The same sentence in Japanese | 42 | 21 |
| A line of JSON about service health | 82 | 36 |
| `INC-1042 2026-12-27T21:40:00Z 2026.12.3` | 39 | 37 |

Identifiers, timestamps and version numbers cost almost one token per character. An agent that stuffs log lines into its prompts fills the window far faster than a chat does. Every reply reports its counts in a `usage` field.

## The context window

Everything competes for the **context window**:

| Uses the window | Note |
|---|---|
| System message and tool descriptions (the names and purposes of functions offered to the model) | Sent on every request |
| Conversation history | Grows with every exchange |
| Retrieved documents and tool results | Often the largest part |
| Hidden reasoning tokens and the answer | Need room left over |

Window sizes differ between models, so check yours. A large window is convenient, but filling it costs money and time, and models can overlook details buried in a long prompt. Lesson 08 covers what to keep.

### The output limit

You can cap the reply length. At the cap the text simply stops. Asking for ten causes of slow web requests with a 25 token limit:

```text
length | 1. **Network Issues**: Slow internet connection or poor network infrastructure can significantly
slow down the speed at which data is transferred between
```

The first field is `finish_reason`. `stop` means the model finished; `length` means your limit cut it off. Code that ignores it will store half a sentence, or half a JSON object (lesson 07).

## The model has no memory

A conversation exists only in your program. To ask a follow-up you send it all again. The notebook asks three short questions and prints each request's input tokens:

![Input tokens for three exchanges of one chat: 39, then 65, then 94, because every request carries everything earlier](images/history-resent.png)

So the tenth exchange costs much more than the first, and takes longer to start, even if the question is short.

## Choosing the next token

At each step the model gives every possible token a score, turned into a probability. A **sampler** picks one. Suppose, with made-up numbers, the text so far is *"The checkout service is"*:

| Next token | Probability |
|---|---|
| slow | 0.55 |
| down | 0.25 |
| healthy | 0.15 |
| everything else | 0.05 |

| Setting | Effect on this example |
|---|---|
| `temperature` near 0 | Almost always "slow" |
| Higher `temperature` | Flattens the numbers, so "healthy" and rarer words win more often |
| `top_p` = 0.8 | Keep the most likely tokens until their probabilities reach 0.8: "slow" and "down" only |
| `top_k` = 1 | Keep only the single most likely token (not part of the OpenAI API) |

The local model ships with `top_k = 1`, so temperature alone changes nothing. The notebook raises `top_k` to 50 with a Foundry Local specific field and asks four times for *"a short codename for a server"*:

```text
top_k=1, temperature 1.3    "ServerVault", "ServerVault", "ServerVault", "ServerVault"
temperature 0.0             "ServerVault", "ServerVault", "ServerVault", "ServerVault"
temperature 0.7             FirenixDB, Atlas Server BTS, SwiftStackServer, "ServerGuard"
temperature 1.3             Herculezux, QuasarNetServer.NetZone_ZoneOne, CloudNode1024, FirestormCloud961
temperature 2.0             Thunderstrike Network Tower, ServerMaster123, Galactorux2 Kyvmata91uxdb3, [...]
temperature 1.3, top_p 0.1  "ServerVault", "ServerVault", "ServerVault", "ServerVault"
```

A setting can be silently ineffective (the first row), and a small `top_p` overrides a high temperature (the last). Change one of the two at a time. Use low values for classification, extraction and tool calling; higher ones only when variety is the point.

### Steady is not correct

At temperature 0, *"What is 4817 * 37?"* returned `176029` three times. The answer is 178229. Temperature controls variety, not truth. Nor does temperature 0 promise identical output across model versions or hardware.

## What a model gets wrong

Two limits catch every team.

**Knowledge cutoff.** Training stops on some date. Asked for the newest .NET version, the local model answered `.NET 6.0`. The course uses .NET 10.

**Hallucination.** When a model lacks a fact, it may fill the gap with something plausible. Asked which engineer owns the payments service, it answered `John Doe`. No such person exists in our data.

The notebook tries two remedies on the same questions:

| Question | Plain | "Say you do not know" | Facts in the prompt |
|---|---|---|---|
| Newest .NET version | .NET 6.0 | version 6.0 | |
| Owner of payments | John Doe | John Doe | **team-orders** |

On this small model the instruction to abstain did not help with these two. Putting the facts in the prompt did. In order of strength:

1. **Give it the facts**, by retrieving documents (lesson 09) or calling tools (lesson 04).
2. **Allow "I do not know"** and tell the model when to say it. It helps, but cannot be relied on.
3. **Check the answer** against a source you trust before acting.

The same applies to arithmetic: calculate in code and pass the result in.

## A sentence for each failure you have seen

The system message is where you shape behaviour. Rather than filling in a template, add a sentence for each failure you actually observe, then test that it helps. Ours:

| What we saw | A sentence that targets it | What code still has to do |
|---|---|---|
| A made-up owner, "John Doe" | "Use only facts in this conversation; say if one is missing." | Supply the facts and check names; the sentence alone did not work |
| Advice about the reader's network in a status update (below) | "Say only what the data shows." | Check drafts with rules (lesson 12) |
| "The checkout service has been restarted", with no restart tool (lesson 01) | "You cannot restart services; name who can." | Check the tool calls and the audit log |
| A tool call written out as text (lesson 01) | "Call the tools to get facts before you answer." | Act only on real tool calls |

Only the first was tested in this lesson's notebook; test the others the same way. Remove contradictions, and keep instructions apart from the data they apply to. The same question under two styles shows how much the format can change while the content stays weak:

```text
--- Reply with a numbered list of at most three actions.
1. Optimize the code to reduce processing time.
2. Use caching to store frequently accessed data.
3. Implement load balancing for faster responses from multiple servers.

--- Reply as a calm status page update.
[...] In the meantime, we recommend checking your network connection or using a different device [...]
```

The status update invents advice about the reader's network. A system message guides behaviour; it is not a fact source or a security boundary (lesson 19).

**Position matters.** The notebook gives two opposite instructions, one before the request and one after. "French, then English" produced English; "English, then French" produced French. The last one won. Larger models handle this better, but do not let position settle a conflict. Azure's [prompting guidance](https://learn.microsoft.com/azure/foundry/openai/concepts/prompt-engineering) notes that later content can carry more weight, and suggests testing repeated instructions at the end of long prompts.

### Show examples (few-shot)

The notebook asks for a severity label, giving only the names `sev1`, `sev2` and `sev3`. The course's severity matrix says what they mean: **sev1**, customers cannot pay or sign in, or a service is down; **sev2**, a customer journey is degraded (error rate above 2% or p95 above 1000 ms); **sev3**, minor or internal impact with a workaround. It then asks again with three worked examples as earlier `user` and `assistant` messages:

| Incident | Names only | With examples |
|---|---|---|
| Nobody can sign in | sev1 | sev1 |
| A typo on the gift card page | sev1 | sev3 |
| Some customers in one country see slow images | sev1 | sev2 |

Without examples the model called everything `sev1`. With them, the labels matched what the matrix suggests. Choose examples that cover each label and the awkward middle; they cost input tokens on every request.

### Ask for the steps

*"1200 requests, 42 failed. What is the error rate in percent?"*

```text
direct:        35%
step by step:  [...] 42 / 1200 = 0.035 [...] So, the error rate is 3.5%.
```

Answering at once was ten times wrong. Writing out the working, called **chain of thought**, gets it right here, because each written step informs the next. It costs output tokens and time, and is not a guarantee. Reasoning models already work through steps internally, so give them the goal and constraints rather than asking for their reasoning.

## Prompt, retrieval or fine-tuning?

![Three problems and their fixes: wrong style or task calls for a better prompt with examples; missing facts call for retrieval or tools; behaviour still inconsistent at scale calls for fine-tuning; measure every step](images/which-fix.png)

[Fine-tuning in Foundry](https://learn.microsoft.com/azure/foundry/fine-tuning/overview) trains a model further on your examples: supervised (show the right answers), preference (show better and worse answers) or reinforcement (score answers with a grader). **Distillation** uses a large model's outputs to train a smaller, cheaper one for a specific task. It can sharpen style, format and tool use and shorten prompts. It does not teach current facts, and it adds training and hosting cost. Try prompting and retrieval first, and compare against the untouched model on held-out tests (lesson 17).

## Streaming and latency

With **streaming**, tokens reach you as they are produced. Total time barely changes, but the user sees something sooner. Measure two numbers: **time to first token**, which the user feels, and **total time**. Three request shapes, median of three runs on a CPU:

| Request | Input | Output | First token | Total |
|---|---|---|---|---|
| Short question, short answer | 39 | 30 | 1.06 s | 4.15 s |
| Short question, long answer | 40 | 150 | 0.41 s | 16.57 s |
| Long input, short answer | 630 | 10 | 5.12 s | 6.52 s |

Long input delays the first token; long output stretches the total. The price of streaming is that you cannot check the whole answer before showing it.

## Reasoning models

**Reasoning models** spend hidden **reasoning tokens** working through a problem before replying. Those are billed as output and take up window space. See [reasoning models in Foundry](https://learn.microsoft.com/azure/foundry/openai/how-to/reasoning). In practice:

| Difference | What to do |
|---|---|
| Output limit | Use `max_completion_tokens` (Chat Completions) or `max_output_tokens` (Responses); both include reasoning tokens, so allow plenty |
| Depth | Set `reasoning_effort`; values such as `low` to `high` depend on the model. More effort, more cost and waiting |
| Sampling | Most do not accept `temperature` or `top_p` |
| Prompting | State the goal and constraints; do not ask them to reveal their reasoning |
| Tools | On several newer GPT models, Chat Completions allows function tools only with `reasoning_effort` set to `none`, or not at all. Use the Responses API |

Use them for planning, debugging and multi-step decisions; a small, fast model for classification and extraction. Paying for deliberation to sort tickets into three bins is waste.

## Choosing a model

| Question | What to check |
|---|---|
| Good enough? | Your own test set (lesson 17); public [benchmarks](https://learn.microsoft.com/azure/foundry/concepts/model-benchmarks) only shortlist |
| Fast enough? | First token and total at your real prompt size |
| Affordable? | Input and output prices, reasoning tokens, calls per task |
| Where does data go? | On device, or which Azure processing location |
| Features? | Tool calling, structured output, images, window size |

Pick the cheapest model that passes, and test again when a model changes or retires.

| | Foundry Local | Foundry Models |
|---|---|---|
| Runs | On your device | In Azure |
| Price | No per-token fee | Per token, or reserved capacity |
| Models | On-device catalogue (51 entries when listed) | Large catalogue including frontier models |
| Built for | One user per device | Many concurrent users |

## Design guidance

- **Supply current or private facts** by retrieval or tools; do not rely on the model's memory of them.
- **Calculate and compare in code.**
- **Set the output limit on purpose** and check `finish_reason`.
- **Keep temperature low** unless variety is the point.
- **Change one thing at a time** (prompt, examples, settings or model) and measure it on the same test set.

## On Azure

**Deployments.** You create a deployment and your code passes its name. The [deployment type](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/deployment-types) decides where requests are processed and how you pay:

| Type | Processing | Billing |
|---|---|---|
| Global Standard | Any Azure region | Per token |
| Data Zone Standard | Within a data zone (US, EU or Asia Pacific) | Per token |
| Standard | Within an Azure geography | Per token |
| Provisioned (global, data zone or regional) | As above | Reserved capacity |
| Batch (global or data zone) | As above, later | Discounted, 24 hour target |

**Two interfaces.**

| | Chat Completions | Responses |
|---|---|---|
| Input | A list of messages | Text or a list of items, plus `instructions` |
| History | You resend it | Optionally kept by the service |
| Reach | Supported almost everywhere | Newer; gets new features first |
| Use it when | Portability matters | New Azure work, reasoning models, tools the service runs for you such as web search |

With Responses you can send only the new question:

```python
new = client.responses.create(model=model, input="My name is Ana and I am on call. Greet me briefly.", store=True)
follow_up = client.responses.create(model=model, input="What is my name?", previous_response_id=new.id)
```

The answer was `Your name is Ana.`, with **73 input tokens** for a four-word question: the server added the history, and you paid for it. In Azure, responses stored this way are kept for 30 days by default; set `store=False` if that is not acceptable ([Responses API](https://learn.microsoft.com/azure/foundry/openai/how-to/responses)). Agent Service keeps conversations under its own rules (lesson 06).

**Prompt caching** reuses an identical opening of 1,024 tokens or more, so keep stable text first ([details](https://learn.microsoft.com/azure/foundry/openai/how-to/prompt-caching)).

**Model router** is a deployment that [picks a model per request](https://learn.microsoft.com/azure/foundry/openai/concepts/model-router) in Balanced (default), Quality or Cost mode. You pay a routing fee plus the chosen model, behaviour varies between models, and the safe context size is that of the smallest one.

To run the notebook against your own deployment, set `MODEL_PROVIDER=foundry` in `.env` (lesson 02).

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| A reply ends mid-sentence | Output limit reached | Check `finish_reason`; raise the limit or shorten the task |
| Confident names, numbers or versions that do not exist | Hallucination or knowledge cutoff | Supply facts; check before acting |
| Arithmetic is wrong | The model predicts digits | Calculate in code |
| Temperature changes nothing | `top_k` 1 or a tiny `top_p` | Check the other sampling settings |
| Every ticket gets the same label | Instruction without examples | Add few-shot examples for each label |
| An instruction is ignored | Contradiction, or a later instruction wins | Remove conflicts; test the order |
| Long chats get slow and dear | Whole history resent | Trim or summarise (lesson 08) |
| `temperature` rejected with an error | Reasoning model | Remove it; use `reasoning_effort` |

## The desk so far

The desk knows what a model can and cannot do, and how to brief it. It still cannot look anything up on its own, so it can only answer from what you paste in. Lesson 04 gives it tools.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. It took about four minutes on our CPU. As you go:

1. In section 2, guess each token count before running the cell.
2. In sections 8 to 11, predict each answer first. Where did you guess wrong?
3. In section 13, decide which number a chat user would care about.

**.NET:** tokens, sampling, the wrong multiplication, streaming and Responses with `IChatClient`, .NET's common interface for chat models ([source](app.cs)). The local model server must be running (`python -m agentlab.server start`):

```bash
cd lessons/03-models
dotnet run app.cs
```

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Bigger model | Better answers | Cost and latency |
| More context | Less trimming code | Cost, delay, details overlooked |
| Few-shot examples | Consistent labels and format | Input tokens on every request |
| Step-by-step working | Better small-model reasoning | Output tokens and time |
| Fine-tuned model | Shorter prompts, steadier style | Training, hosting and upkeep |
| Server-side history | Less code | Data stored by the service; same token cost |

## Check yourself

**1. Why does the tenth exchange of a chat cost more than the first?**

<details>
<summary>Answer</summary>

The model keeps no memory, so every request carries the earlier messages. Server-side state saves you sending them, but they are still processed and counted.

</details>

**2. The assistant names an owner who does not exist. What is this, and what do you do?**

<details>
<summary>Answer</summary>

A hallucination. Put the real data in the prompt through retrieval or a tool, allow "I do not know", and check names against the source before acting. An instruction alone did not stop it here.

</details>

**3. You set temperature to 1.3 and every reply is identical. Name a possible cause.**

<details>
<summary>Answer</summary>

Another setting overrides it: `top_k = 1` on the local model, or a very small `top_p`. Some hosted reasoning models reject temperature altogether.

</details>

**4. A model labels every ticket `sev1`. Name two changes to try before fine-tuning.**

<details>
<summary>Answer</summary>

Describe each level in the instructions, and add a few examples covering all three labels. Then measure on a test set.

</details>

**5. Your chat is slow to start, though answers are short. What do you look at first?**

<details>
<summary>Answer</summary>

Input size. In the table, 630 input tokens took about five seconds to the first token. Trim history and retrieved text, and stream the reply.

</details>

**6. You need answers about last week's incidents. Should you fine-tune?**

<details>
<summary>Answer</summary>

No. Those are current facts. Retrieve them or call a tool and put them in the prompt. Fine-tuning changes behaviour and style; it does not keep knowledge up to date.

</details>

## Key points

- Models read and write tokens, one at a time; input and output must fit the context window.
- The model remembers nothing. History is resent and paid for.
- Temperature changes variety, not truth.
- Expect made-up answers and stale knowledge; give facts and check.
- Clear instructions, examples and written steps help, and the order of instructions matters.
- Fix missing facts with retrieval, not fine-tuning.
- Choose models with your own tests.

## Read more

- [Foundry Models overview](https://learn.microsoft.com/azure/foundry/concepts/foundry-models-overview)
- [Prompt engineering techniques](https://learn.microsoft.com/azure/foundry/openai/concepts/prompt-engineering)
- [Reasoning models](https://learn.microsoft.com/azure/foundry/openai/how-to/reasoning)
- [Fine-tuning overview](https://learn.microsoft.com/azure/foundry/fine-tuning/overview)
- [Deployment types](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/deployment-types)
- [Responses API](https://learn.microsoft.com/azure/foundry/openai/how-to/responses)
