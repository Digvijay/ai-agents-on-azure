# 02. Foundry projects and models

[Previous: Agents on Azure](../01-agents-on-azure/README.md) | [Course home](../../README.md) | [Next: Models](../03-models/README.md)

**Time:** 60 to 75 minutes | **Runs on:** free local model; the deployment steps need an Azure subscription | **You need:** lesson 01

**After this lesson you can** explain how models are organised in Microsoft Foundry, deploy one, connect to it without a password in your code, read the errors you will meet in the first week, and estimate what it will cost.

## In plain words

Think of an airline that uses a large airport. The airport is one address with its own security: it checks who you are before you go anywhere. Each airline has its own space there, its own staff and its own rules about who may do what. To send passengers, an airline does not ask for "an aeroplane". It asks for the flight it scheduled, under the flight number it chose. That flight carries only so many people an hour, every trip burns fuel somebody pays for, and one day the aircraft type is withdrawn from service and another takes its place, on a date announced in advance.

Renting a model in the cloud works the same way. One address checks your identity. Each team has its own space. You call a model by a name you chose. It has a speed limit, you pay for every piece of text it reads and writes, and sooner or later it retires.

## Words you will meet

| Word | Meaning |
|---|---|
| Foundry resource | The Azure object that holds your address, access rules and model deployments |
| Project | One team's space inside the resource |
| Deployment | Your named, running copy of one version of a model |
| Endpoint | The web address your program sends requests to |
| SDK (software development kit) | A library you call instead of writing web requests by hand |
| Token | A piece of text, often a short word or part of one; models are billed by it |
| Access token | A short-lived sign-in pass, which has nothing to do with text tokens |
| Role | A named set of things an identity is allowed to do |
| Quota | How much you may send per minute |

## The problem

In lesson 01 an agent was a program that asks a model what to do next, does it, and asks again. That leaves a practical question: where is the model?

On your laptop it can be a small one, free and private. That is how this course starts, and it is enough to learn the mechanics. A real operations desk needs more: a stronger model, many users at once, access rules, and a bill somebody can explain. In Azure that service is **Microsoft Foundry**.

The first day with any cloud model tends to go the same way. You copy an **API key** (a long password for a service) into a file. It works. Then someone asks who else has the key, why requests sometimes fail with "too many requests", what happens when the model is withdrawn, and why the invoice is higher than expected. This lesson answers those before they are asked.

## How it fits together

Three things nest inside each other. The **Foundry resource** holds the address and the rules. A **project** is one team's space in it. A **model deployment**, with a name you chose, does the work. Your code does not ask for "a model" in general: it goes to the resource's address, shows who it is, and asks for a deployment by name.

![An Azure subscription contains a resource group, which contains one Foundry resource with two model deployments and two projects. Your code sends a request to the resource and names a deployment.](images/foundry-hierarchy.png)

## The pieces, from the outside in

### Subscription and resource group

An **Azure subscription** is the account that gets billed. Inside it, a **resource group** is a folder for things that belong together. Delete the group and everything in it goes, which is the easiest way to be sure you stop paying after an experiment.

A **resource** is one thing Azure runs for you, such as a database or a Foundry resource.

### The Foundry resource

The Foundry resource is where the shared decisions live: the address your code calls, network rules, whether password-style keys are allowed, and the model deployments. In Azure's own naming it is a `Microsoft.CognitiveServices/accounts` resource of kind `AIServices`, which is what you will see in templates and error messages.

### Projects

A project is a child of the resource. It holds the things one team builds: agents, files, evaluations, and who may touch them. Several projects share the resource's deployments. One project per application and environment keeps permissions and costs readable.

An **endpoint** is the web address your program sends requests to. You will use two, for different jobs: one to call models, and one for a project, used for agents (lesson 06).

```
https://<resource>.openai.azure.com/openai/v1/                        calls to models
https://<resource>.services.ai.azure.com/api/projects/<project>       the project
```

### Deployments, models and versions

Three words that are easy to mix up:

| Word | Means | Example |
|---|---|---|
| Model | A family of trained model | `gpt-5.4-mini` |
| Version | One dated release of it | `2026-03-17` |
| Deployment | Your running copy, with a name, a type and a rate limit | a deployment you call `gpt-5.4-mini` |

The deployment name is what your code sends. You can call it anything. This course names each deployment after its model so that the settings are obvious.

Foundry also offers **instant access**, a preview feature that lets you call some models by name without creating a deployment first. The rest of this lesson uses deployments, which give you a named thing to limit, monitor and pin.

## Which model? The catalogue is wide

The Foundry **model catalogue** lists what you can deploy: more than 10,000 models from many makers ([overview](https://learn.microsoft.com/azure/foundry/concepts/foundry-models-overview)). This course deploys OpenAI models, but that is one choice among many.

| Group | What you get | For example |
|---|---|---|
| Sold by Azure | Hosted and billed by Microsoft, under Microsoft's product terms, with Microsoft support | OpenAI and Microsoft models, and others such as DeepSeek |
| From partners and community | Developed and supported by the maker | Anthropic, open models from Hugging Face |

Start from the job, not the famous name:

- **Features.** Does it need to call your code (tool calling, lesson 04) or return fixed JSON (lesson 07)? The model's catalogue page lists what it supports.
- **Difficulty and volume.** A large **reasoning model** thinks through hidden steps before answering. A small one is cheaper and faster for thousands of easy requests.
- **Input.** Text only, or images and audio too? Search needs an **embedding model**, a different kind that turns text into numbers (lesson 09).
- **Where and on what terms.** Is it offered in your region and deployment type? Who supports it, and under which licence?

Then try two or three on your own questions (lesson 17). Published benchmarks make a shortlist, not a decision. Switching can be small: the same OpenAI-compatible address also serves chat requests for some other makers' models, such as DeepSeek and Grok, so often only the deployment name changes. Not every model supports every option ([API versions](https://learn.microsoft.com/azure/foundry/openai/api-version-lifecycle)).

## One request and what comes back

The course code uses the OpenAI SDK, which may look odd in an Azure course. Foundry offers an OpenAI-compatible address, so the same library talks to Azure and to the model on your laptop, and only the settings change.

Here is what the first notebook cell prints, using the local model:

```text
model asked for: qwen2.5-1.5b-instruct-generic-cpu:4
model that answered: qwen2.5-1.5b-instruct-generic-cpu:4
finish_reason: stop
A model deployment involves making machine learning models accessible and usable in
real-world applications to solve specific problems or improve existing processes.
input tokens 39, output tokens 24
```

Two of those lines matter for the rest of your career with models.

**Tokens** are the pieces a model reads and writes, usually a short word or part of one. Cloud models bill by the token, separately for input and output, so every reply tells you both counts. (The sign-in *access token* further down is a different thing with a similar name.)

**`finish_reason`** says why the model stopped. `stop` means it was done. Anything else means something cut it off.

### Failure 1: asking for something that is not there

The notebook asks the local server for a cloud model name:

```text
NotFoundError Error code: 404 - Model not found: No model matching 'gpt-5.4-mini'
```

Azure also answers **404** when no deployment has the name you sent. When you see it, check the deployment name and the endpoint address before anything else. It is rarely the code.

### Failure 2: the answer that is silently cut off

Allow only 8 output tokens and ask the same question:

```text
'A model deployment involves making machine learning models'
finish_reason: length
```

No exception, no warning. The sentence simply ends. If your program passes that on, a user reads half an instruction. Check `finish_reason` wherever a truncated answer would matter. This gets more likely with reasoning models, whose hidden thinking counts against the same output limit (lesson 03).

## What you send is what you pay for

A model keeps nothing between requests. Everything it should know goes into each one. The notebook asks the same question with more in front of it:

```text
question only        39 input tokens
+ system prompt      37 input tokens
+ four runbooks     338 input tokens
```

A **system prompt** is a standing instruction sent ahead of the question. The second line looks odd: adding one made the request smaller. The reason is that the local model's template adds a default system message when you send none, so ours replaced it. Measured with a two letter question: 30 input tokens with no system message, 15 with a one letter one. The lesson is not about this model. It is that **you should read `usage` rather than guess**.

The third line is the one to remember. Four short runbooks made the request almost nine times larger. Multiply by your traffic. With made-up prices (1.0 per million input tokens, 4.0 per million output, **not** Azure's), 10,000 requests a day with 40 output tokens each costs:

| Request | Input tokens | Currency units a month |
|---|---|---|
| Question only | 39 | 59.70 |
| With four runbooks | 338 | 149.40 |

Instructions, conversation history, tool descriptions and retrieved documents are all input. They usually dwarf the question.

## Choosing where and how a model runs

When you deploy, you pick a **deployment type**. It decides where prompts are processed and how you pay.

| Type | Name in code | Prompts may be processed | You pay | Choose it when |
|---|---|---|---|---|
| Global Standard | `GlobalStandard` | In any Azure region | Per token | No residency rule. The usual default |
| Data Zone Standard | `DataZoneStandard` | Within a data zone (US, EU or Asia Pacific) | Per token | Processing must stay in that zone |
| Standard | `Standard` | Within one Azure geography | Per token | Stricter residency, fewer models |
| Provisioned | `...ProvisionedManaged` | Global, zone or geography | For reserved capacity | Steady high volume, predictable speed |
| Batch | `GlobalBatch`, `DataZoneBatch` | Global or zone | Discounted | Large jobs that can wait up to about a day |

A **residency rule** is a legal or company rule about where data may be handled. Stored data stays in your chosen geography in all cases. **Processing** is what differs, so if you have a rule about where data may go, a Global type may break it even though your resource is in the right region. Ask whoever owns compliance ([deployment types](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/deployment-types)).

Not every model exists in every region or type. Check [region availability](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability) before you choose a region, then prefer one near your users and data.

## Quota: a speed limit

**Quota** is how much you may send, in tokens per minute and requests per minute. It is not a spending limit. You allocate part of your quota to each deployment as its **capacity**, in thousands of tokens per minute. Foundry is moving quota to the subscription level, so Global Standard deployments of the same model and version share one pool across regions ([quotas and limits](https://learn.microsoft.com/azure/foundry/openai/quotas-limits)).

The surprise is how usage is counted. Azure estimates each request **before** running it, from the prompt plus the maximum output you allowed. A request that permits 8,000 output tokens and writes 50 still counts as large. The arithmetic for a capacity of 30 (30,000 tokens a minute) and a 1,000 token prompt:

```text
capacity 30, max output   200: about 25 requests per minute
capacity 30, max output  2000: about 10 requests per minute
capacity 30, max output  8000: about 3 requests per minute
```

Over the limit, the service answers **429 Too Many Requests** and says how long to wait. The notebook has a tiny local server play that role. The OpenAI SDK retries by itself:

```text
  attempt at +0.0s
  attempt at +0.5s
  attempt at +1.0s
RateLimitError Error code: 429 - Rate limit is exceeded.
```

Three attempts, half a second apart as instructed, then the error reaches your code. Keep retries bounded. A loop that retries forever turns a rate limit into an outage, and rejected requests can count against you too.

Free trial, student and Visual Studio subscriptions sit in the **free tier**, which cannot request more quota and may have none at all for newer models. Check before you deploy.

## Signing in without a key

A Foundry resource can issue **API keys**: long passwords that grant full access. They end up in files, chats and screenshots, and they do not say who used them.

The alternative is **Microsoft Entra ID**, Azure's sign-in service. Your code asks for a short-lived **token** that says who you are. The resource checks that token and then checks your **role**, which says what you may do. This is called **keyless authentication**.

![Your code gets a token from Microsoft Entra ID, sends it with the request, and the Foundry resource checks the role. A missing sign-in fails in your process. A missing role is refused by the service.](images/keyless-auth.png)

In code it is one object, `DefaultAzureCredential`. The course helper does this for every lesson:

```python
from azure.identity import DefaultAzureCredential, get_bearer_token_provider

token_provider = get_bearer_token_provider(DefaultAzureCredential(), "https://ai.azure.com/.default")
client = OpenAI(base_url=FOUNDRY_BASE_URL, api_key=token_provider)
```

`DefaultAzureCredential` tries a list of places for a sign-in: environment variables, then a **managed identity** (an identity Azure creates and looks after for a program running in Azure, with no password), then developer tools such as the Azure CLI. The same code therefore works on your laptop after `az login` and in Azure with no secret at all.

### Failure 3: not signed in

On a machine with no sign-in, here is part of the real message:

```text
ClientAuthenticationError
DefaultAzureCredential failed to retrieve a token from the included credentials.
Attempted credentials:
	EnvironmentCredential: EnvironmentCredential authentication unavailable. ...
	ManagedIdentityCredential: ManagedIdentityCredential authentication unavailable,
	    no response from the IMDS endpoint.
	AzureCliCredential: Azure CLI not found on path
	AzureDeveloperCliCredential: Azure Developer CLI could not be found. ...
```

It is long but precise: each line is one place it looked and why that place had nothing. The **IMDS endpoint** is a web address that exists only inside Azure, where a program asks for its managed identity's access token, so on a laptop that line is expected. Read the line for the method you **meant** to use. Here the fix is to install a sign-in tool and use it. This error happens before anything reaches Azure.

A **403**, or a **401** with a valid token, is different: Azure knows who you are and your role does not allow the call ([HTTP errors](https://learn.microsoft.com/azure/foundry/openai/how-to/troubleshoot-errors)).

### Which role

| You want to | Role on the Foundry resource |
|---|---|
| Call models and build agents | **Foundry User** |
| Only call an existing agent | **Foundry Agent Consumer** |
| Manage projects and deployments as well | Foundry Owner or Foundry Account Owner |

The Azure **Owner** and **Contributor** roles can create and delete the resource but do not include the right to use it. Azure separates managing a resource from using its data, so being Owner of a subscription and getting a 403 from a model is not a contradiction ([roles in Foundry](https://learn.microsoft.com/azure/foundry/concepts/rbac-foundry)). New role assignments take a few minutes to apply.

## Models retire

A hosted model version is a dependency with an end date. After retirement, requests to it fail. A version moves through up to five stages ([lifecycle policy](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirements)):

| Stage | Can you create a new deployment? | What it means for you |
|---|---|---|
| Preview | Yes | For experiments: it can go with 15 days' notice |
| Generally available | Yes | Build on it. At least 6 or 12 months of life from launch, depending on the family, and 60 days' notice |
| Legacy (not every model) | Yes, until the next stage | Newer models exist. Plan the move |
| Deprecated (not every model) | Only if your subscription has deployed that version before | Move now |
| Retired | No | Requests return `410 Gone` |

A snapshot from 28 December 2026, as the notebook prints it:

```text
gpt-4.1-mini             2025-04-14   retires 2027-04-14  in 107 days  <-- plan the move now
gpt-5.4-mini             2026-03-17   retires 2027-09-21  in 267 days
text-embedding-3-small   1            retires 2028-02-09  in 408 days
```

Your numbers will differ with the date. Always check the [retirement schedule](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule) before deploying. Standard deployments can be upgraded automatically, which keeps you running and can change behaviour without a code change. You choose this with the deployment's `versionUpgradeOption`. Either way, keep a set of test questions so you can compare before and after (lesson 17).

## Design guidance

- **Put model names in settings, not in code.** A retirement then needs a configuration change.
- **Use keyless sign-in from the first day.** Turning keys off later breaks whatever quietly relied on them.
- **Separate environments** into different resources or at least projects, so a test cannot spend production quota.
- **Set a maximum output** that fits the job. It controls both cost and how much quota each request claims.
- **Log `usage` and `finish_reason`** for every call. They explain most surprises.
- **Set a budget alert.** Capacity limits speed, not total spend.

## On Azure

The course ships a [Bicep file](../../infra/README.md). Bicep is Azure's language for describing resources in a text file, so you can create everything with one command and delete it afterwards. Read it in three parts. First, **what it creates**, as the notebook lists it:

```text
account              Microsoft.CognitiveServices/accounts
project              Microsoft.CognitiveServices/accounts/projects
chat                 Microsoft.CognitiveServices/accounts/deployments
embedding            Microsoft.CognitiveServices/accounts/deployments
callerRole           Microsoft.Authorization/roleAssignments
projectRole          Microsoft.Authorization/roleAssignments
search               Microsoft.Search/searchServices  if (deploySearch)
...
```

The `account` is the Foundry resource, and the two `roleAssignments` give Foundry User to you and to the project's own identity. The search service is optional and belongs to lesson 10.

Second, **two settings on the resource**:

```bicep
disableLocalAuth: true          // no API keys, only Microsoft Entra ID
allowProjectManagement: true    // this resource can hold projects
```

Third, **the two models**, both set as parameters: `gpt-5.4-mini` for chat and `text-embedding-3-small` for search (lesson 09).

To switch the whole course to your deployments, put the outputs in `.env` (the course's settings file) and sign in:

```
MODEL_PROVIDER=foundry
FOUNDRY_BASE_URL=https://<resource>.openai.azure.com/openai/v1/
FOUNDRY_CHAT_MODEL=gpt-5.4-mini
FOUNDRY_EMBED_MODEL=text-embedding-3-small
```

No lesson code changes, because every lesson asks the shared helper for its client. Cells that demonstrate local behaviour stay local, and switching costs money.

Once you have a project, you can list its deployments from code. Without one, the notebook sends the same call to a fake network so you can see the request:

```text
token requested for scope: https://ai.azure.com/.default
GET https://example.services.ai.azure.com/api/projects/demo/deployments?api-version=v1
Authorization: Bearer not-a-real-token
canned-example       gpt-5.4-mini 2026-03-17 GlobalStandard capacity 30
```

The last line is a canned reply, not a real deployment. The first three are what the SDK really does: ask for an access token for Foundry, then send it with the request as a "bearer" token, meaning whoever carries it is let in.

### Optional depth: keeping traffic private

By default the resource's address is reachable from the internet, protected by sign-in. An organisation that needs more can give the resource a **private endpoint**, an address inside its own virtual network, and turn public access off ([network isolation](https://learn.microsoft.com/azure/foundry/how-to/configure-private-link)). Outbound traffic, for example from agents to your data, needs planning as well. It changes who can reach what, including your own test tools, so decide early. The course's Bicep does not set it up.

## Common mistakes

| Symptom | Likely cause | Fix |
|---|---|---|
| 404 "model not found" or "deployment not found" | The name sent is not a deployment name, or the address is wrong | Check the deployment name, then the endpoint |
| An answer stops mid-sentence with no error | The output limit was reached (`finish_reason: length`) | Check `finish_reason`; raise the limit or ask for less |
| `DefaultAzureCredential failed to retrieve a token` | No sign-in on this machine | Sign in with `az login`, then read the line for the method you meant |
| 403 although you own the subscription | Owner does not include using the model | Assign Foundry User on the resource and wait a few minutes |
| 429 under light traffic | A high maximum output makes each request claim a lot of quota | Set a realistic maximum, or raise capacity |
| Requests start returning 410 | The model version has retired | Deploy a current version, test it, change the setting |
| Token counts differ from what you expected | Something adds text you did not write, as the local model's default system message does | Read `usage` |

## The desk so far

The operations desk agent now has a home for its model: you can deploy it, sign in without a key and estimate the bill. The agent still knows nothing about your services, cannot look anything up and remembers nothing between requests. Lesson 03 looks at what the model does with the text you send it.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. As you go:

1. Before section 2, guess what happens when the output limit is too small. Error, or short answer?
2. In section 3, predict the input tokens for the runbooks, then check.
3. In section 6, find the line in the error that matches how you would sign in.

**.NET:** the same request, the two failures and the retirement dates in C#:

```bash
cd lessons/02-foundry-projects-models
dotnet run app.cs
```

**With a subscription:** follow [infra/README.md](../../infra/README.md), fill in `.env`, run `az login`, and run both again. Delete the resource group when you finish.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Cloud model instead of local | Far stronger answers, many users | Cost per request, data leaves your machine |
| Global Standard | Lowest price, newest models | No guarantee about where prompts are processed |
| High capacity | Fewer 429 errors | A bug can spend money faster |
| Automatic version upgrade | No outage at retirement | Behaviour can change under you |
| One shared resource | One place to manage | Teams compete for quota and share settings |
| Keyless sign-in | No secrets to leak, access per person | Roles to manage, and a short delay after changes |

You do not need any of this to learn how agents work, and you should not create cloud resources just to follow along. The local model is enough until you care about quality, scale or sharing.

## Check yourself

**1. Your code sends `model="gpt-5.4-mini"` and gets a 404. Name two likely causes.**

<details>
<summary>Answer</summary>

No deployment has that name (it may be spelled differently, or never created), or the address points at the wrong resource. The name your code sends is the deployment name, not the model family.

</details>

**2. A request allows 8,000 output tokens and the answer is 50 tokens long. What did it cost, and what did it use of your quota?**

<details>
<summary>Answer</summary>

You are billed for the input tokens and about 50 output tokens (plus any hidden reasoning tokens). The quota estimate was made before the request ran and included the 8,000 you allowed, so it used far more of your rate limit than the bill suggests.

</details>

**3. You are Owner of the subscription and a model call returns 403. Why?**

<details>
<summary>Answer</summary>

Owner lets you manage resources. It does not include the data actions needed to use them. Assign yourself Foundry User on the Foundry resource and wait a few minutes for it to apply.

</details>

**4. Why is a deprecated model a problem for a new project even though it still works?**

<details>
<summary>Answer</summary>

Only subscriptions that already deployed it can create new deployments of it, and it has a retirement date. A new project may be unable to deploy it at all, and would have to move soon anyway.

</details>

**5. The reply ends in the middle of a sentence and no error was raised. What do you check?**

<details>
<summary>Answer</summary>

`finish_reason`. The value `length` means the output limit was reached. Raise the limit or ask for a shorter answer, and handle that case in code.

</details>

**6. Why does the same code work on your laptop and in Azure with no key in either place?**

<details>
<summary>Answer</summary>

`DefaultAzureCredential` looks for whatever sign-in the environment offers: a developer tool such as the Azure CLI on your laptop, a managed identity in Azure. Both produce a short-lived token, and a role decides what that identity may do.

</details>

## Key points

- A Foundry resource holds deployments and settings. A project holds one team's work.
- Your code calls a deployment by name.
- Everything you send is billed as input.
- Quota limits speed. It is estimated from the maximum you allow, not from what comes back.
- Use Microsoft Entra ID and roles instead of keys.
- Every model version retires. Plan the move before the date.

## Read more

- [Create a Foundry resource with Bicep](https://learn.microsoft.com/azure/foundry/how-to/create-resource-template)
- [Deployment types](https://learn.microsoft.com/azure/foundry/foundry-models/concepts/deployment-types) and [quotas and limits](https://learn.microsoft.com/azure/foundry/openai/quotas-limits)
- [Role-based access control in Foundry](https://learn.microsoft.com/azure/foundry/concepts/rbac-foundry)
- [Model lifecycle](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirements) and [retirement schedule](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule)
- [Pricing](https://azure.microsoft.com/pricing/details/cognitive-services/openai-service/)
