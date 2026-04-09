# Multi-Turn Customer Support — Declarative Workflow Sample

This sample demonstrates a **multi-turn conversation pattern** using [Microsoft Agent Framework](https://github.com/microsoft/agent-framework) declarative workflows. It showcases three agents working together to handle customer support requests, with each agent able to ask **clarifying questions** before proceeding to the next stage.

## Scenario

A customer contacts Contoso Electronics support. The workflow orchestrates three specialized agents:

```
┌─────────────────┐     ┌──────────────────┐     ┌──────────────────┐
│   IntakeAgent    │────▶│ DiagnosticAgent   │────▶│ ResolutionAgent   │
│                  │     │                   │     │                   │
│ • Greets user    │     │ • Looks up order  │     │ • Summarizes case │
│ • Asks for name  │     │ • Troubleshoots   │     │ • Closes ticket   │
│ • Asks for order │     │ • Asks follow-ups │     │   — OR —          │
│ • Asks for issue │     │ • Confirms fix    │     │ • Escalates       │
│                  │     │                   │     │ • Gathers contact │
│  (multi-turn)    │     │  (multi-turn)     │     │  (multi-turn)     │
└─────────────────┘     └──────────────────┘     └──────────────────┘
```

### Key Patterns Demonstrated

| Pattern | How It's Used |
|---|---|
| **Multi-turn clarifying questions** | `IntakeAgent` asks for name, order number, category, and description one at a time |
| **External loop** | `externalLoop.when` condition keeps the agent in a conversation loop until a condition is met |
| **Structured JSON output** | Each agent returns structured data via `ResponseTextFormat.CreateJsonSchemaFormat` |
| **Structured input arguments** | `DiagnosticAgent` and `ResolutionAgent` receive intake data via `StructuredInputs` |
| **Function tool invocation** | `DiagnosticAgent` calls `LookupOrder`, `CheckShippingStatus`, and `InitiateRefund` |
| **Conditional branching** | Workflow branches on resolved vs. escalation using `ConditionGroup` |
| **Conversation isolation** | `CreateConversation` gives each agent a fresh conversation context |
| **Agent handoff with data** | Intake results flow into diagnostic args, diagnostic results flow into resolution |

## Workflow YAML Structure

```yaml
# Simplified view of the workflow
IntakeAgent (externalLoop until IsInfoComplete)
  ↓ passes CustomerName, OrderNumber, IssueCategory, IssueSummary
DiagnosticAgent (externalLoop until IsResolved or NeedsEscalation)
  ↓ branches on outcome
  ├─ Resolved → ResolutionAgent (summary)
  └─ Escalated → ResolutionAgent (externalLoop to gather contact info)
```

## Sample Conversation

```
INPUT: I'm having a problem with my recent order.

INTAKEAGENT:
Hello! Welcome to Contoso Electronics support. I'm sorry to hear you're
having trouble. I'd love to help! Could you please tell me your name?

INPUT: Jane

INTAKEAGENT:
Nice to meet you, Jane! Could you share your order number?
It usually looks like ORD-XXXXX.

INPUT: ORD-10042

INTAKEAGENT:
Thanks, Jane. What kind of issue are you experiencing?
Is it related to shipping, a product defect, a return/refund,
billing, or something else?

INPUT: The headphones I received aren't working properly

───────────────────────────────────
✓ Issue intake complete. Starting diagnosis...
Customer: Jane
Issue: Received wireless headphones that are not working properly.
───────────────────────────────────

DIAGNOSTICAGENT:
I've looked up your order ORD-10042. I can see you ordered the
Wireless Headphones Pro X3, delivered on April 1st. Let me help
troubleshoot. First, have you tried resetting the headphones by
holding the power button for 10 seconds?

INPUT: Yes, I tried that but they still don't turn on

DIAGNOSTICAGENT:
I understand. Let's try another approach — can you check if the
headphones charge when connected via USB? The LED should turn red.

INPUT: No, no LED at all when I plug them in

DIAGNOSTICAGENT:
It sounds like this may be a hardware defect. I can process a
refund for you. Would you like me to initiate a refund?

INPUT: Yes, please

RESOLUTIONAGENT:
Great news, Jane! I've processed your refund. Here's your summary:
- Refund REF-A3B2C1D4 initiated for $149.99
- Expected processing: 5-7 business days
- Case reference: CS-2026-04-09-001
Is there anything else I can help you with?
```

## Configuration

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- An [Azure AI Foundry](https://learn.microsoft.com/azure/ai-foundry) project
- Azure CLI for authentication (`az login`)

### Required Settings

| Setting | Description |
|---|---|
| `AZURE_AI_PROJECT_ENDPOINT` | Your Azure AI Foundry project endpoint URL |
| `AZURE_AI_MODEL_DEPLOYMENT_NAME` | Model deployment name (e.g., `gpt-4o`) |

### Configure with .NET Secret Manager

```bash
cd MultiTurnCustomerSupport
dotnet user-secrets init
dotnet user-secrets set "AZURE_AI_PROJECT_ENDPOINT" "https://your-project.cognitiveservices.azure.com/"
dotnet user-secrets set "AZURE_AI_MODEL_DEPLOYMENT_NAME" "gpt-4o"
```

Or via environment variables (PowerShell):

```powershell
$env:AZURE_AI_PROJECT_ENDPOINT = "https://your-project.cognitiveservices.azure.com/"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "gpt-4o"
```

### Authenticate

```bash
az login
az account get-access-token
```

## Running the Sample

```bash
cd MultiTurnCustomerSupport
dotnet run
```

Or with an initial message:

```bash
dotnet run "I need help with order ORD-10042, the headphones don't work"
```

## Project Structure

```
MultiTurnCustomerSupport/
├── MultiTurnCustomerSupport.yaml   # Declarative workflow definition
├── Program.cs                      # Agent definitions and entry point
├── OrderPlugin.cs                  # Mock order management tools
├── MultiTurnCustomerSupport.csproj # Project file
├── Properties/
│   └── launchSettings.json         # Default launch configuration
└── README.md                       # This file
```

## How the Multi-Turn Pattern Works

The core of the multi-turn pattern is the `externalLoop` on `InvokeAzureAgent`:

```yaml
- kind: InvokeAzureAgent
  id: intake_agent
  agent:
    name: IntakeAgent
  input:
    externalLoop:
      when: =Not(Local.IntakeResult.IsInfoComplete)
  output:
    responseObject: Local.IntakeResult
```

This tells the workflow engine to:
1. Invoke the agent and stream its response to the user
2. Check the structured JSON output against the `when` condition
3. If the condition is true (info NOT complete), **yield to the user for input**
4. Resume the same agent with the user's response in the conversation
5. Repeat until the condition becomes false

The agent's structured output schema (e.g., `IsInfoComplete: false`) acts as the **loop control**, while the natural language portion of the response provides the clarifying question shown to the user.
