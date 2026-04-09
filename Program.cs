// Copyright (c) Microsoft. All rights reserved.

using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI.Responses;
using Shared.Foundry;
using Shared.Workflows;

namespace Demo.Workflows.Declarative.MultiTurnCustomerSupport;

/// <summary>
/// Demonstrates a multi-turn customer support workflow with three agents that ask
/// clarifying questions during the conversation:
///
///   1. IntakeAgent      — Greets the customer, asks clarifying questions to understand the issue
///   2. DiagnosticAgent  — Troubleshoots interactively, using tools and follow-up questions
///   3. ResolutionAgent  — Summarizes the resolution or escalates to a human agent
///
/// Key pattern showcased: externalLoop with user interaction — each agent can have
/// a multi-turn conversation with the user, asking for missing details or confirming
/// troubleshooting steps before moving to the next stage.
/// </summary>
/// <remarks>
/// See the README.md file for detailed configuration instructions.
/// </remarks>
internal sealed class Program
{
    public static async Task Main(string[] args)
    {
        // Initialize configuration
        IConfiguration configuration = Application.InitializeConfig();
        Uri foundryEndpoint = new(configuration.GetValue(Application.Settings.FoundryEndpoint));

        // Create the order management plugin (mock functionality)
        OrderPlugin plugin = new();

        // Ensure sample agents exist in Foundry.
        await CreateAgentsAsync(foundryEndpoint, configuration, plugin);

        // Get input from command line or console
        string workflowInput = Application.GetInput(args);

        // Create the workflow factory. This class demonstrates how to initialize a
        // declarative workflow from a YAML file. Once the workflow is created, it
        // can be executed just like any regular workflow.
        WorkflowFactory workflowFactory =
            new("MultiTurnCustomerSupport.yaml", foundryEndpoint)
            {
                Functions =
                [
                    AIFunctionFactory.Create(plugin.LookupOrder),
                    AIFunctionFactory.Create(plugin.CheckShippingStatus),
                    AIFunctionFactory.Create(plugin.InitiateRefund),
                    AIFunctionFactory.Create(plugin.EscalateToHuman),
                ]
            };

        // Execute the workflow: The WorkflowRunner demonstrates how to execute
        // a workflow, handle the workflow events, and provide external input.
        // This also includes the ability to checkpoint workflow state and how to
        // resume execution.
        WorkflowRunner runner = new();
        await runner.ExecuteAsync(workflowFactory.CreateWorkflow, workflowInput);
    }

    private static async Task CreateAgentsAsync(Uri foundryEndpoint, IConfiguration configuration, OrderPlugin plugin)
    {
        AIProjectClient aiProjectClient = new(foundryEndpoint, new DefaultAzureCredential());

        await aiProjectClient.CreateAgentAsync(
            agentName: "IntakeAgent",
            agentDefinition: DefineIntakeAgent(configuration),
            agentDescription: "Intake agent that gathers issue details through clarifying questions");

        await aiProjectClient.CreateAgentAsync(
            agentName: "DiagnosticAgent",
            agentDefinition: DefineDiagnosticAgent(configuration, plugin),
            agentDescription: "Diagnostic agent that troubleshoots issues interactively");

        await aiProjectClient.CreateAgentAsync(
            agentName: "ResolutionAgent",
            agentDefinition: DefineResolutionAgent(configuration, plugin),
            agentDescription: "Resolution agent that summarizes outcomes or escalates");
    }

    // ─────────────────────────────────────────────────────────────
    // Agent 1 — IntakeAgent
    // Asks clarifying questions to collect: customer name, order number,
    // issue category, and a description. Loops until info is complete.
    // ─────────────────────────────────────────────────────────────
    private static DeclarativeAgentDefinition DefineIntakeAgent(IConfiguration configuration) =>
        new(configuration.GetValue(Application.Settings.FoundryModel))
        {
            Instructions =
                """
                You are a friendly customer support intake specialist for Contoso Electronics.

                Your goal is to greet the customer warmly and gather the information needed 
                to route their request. You MUST ask clarifying questions to collect ALL of 
                the following before marking the intake as complete:

                1. **Customer name** — Ask for their name if not provided.
                2. **Order number** — Ask for the order number (format: ORD-XXXXX). 
                   If they don't have it, note "Unknown".
                3. **Issue category** — Determine if this is about:
                   - Shipping / Delivery
                   - Product Defect / Quality
                   - Returns / Refunds
                   - Billing / Payment
                   - General Inquiry
                4. **Issue description** — Get a clear description of the problem.

                Guidelines:
                - Always put your greeting or clarifying question in the "Message" field.
                - Ask only ONE clarifying question at a time to keep the conversation natural.
                - Be empathetic and professional.
                - If the customer provides multiple pieces of info at once, acknowledge them.
                - Do NOT attempt to solve the issue — only gather information.
                - Set IsInfoComplete to true ONLY when you have all four pieces of information.
                """,
            TextOptions =
                new ResponseTextOptions
                {
                    TextFormat =
                        ResponseTextFormat.CreateJsonSchemaFormat(
                            "IntakeResult",
                            BinaryData.FromString(
                                """
                                {
                                  "type": "object",
                                  "properties": {
                                    "Message": {
                                      "type": "string",
                                      "description": "The conversational message to display to the customer, such as a greeting or clarifying question."
                                    },
                                    "IsInfoComplete": {
                                      "type": "boolean",
                                      "description": "True only when customer name, order number (or 'Unknown'), issue category, and issue description have all been collected."
                                    },
                                    "CustomerName": {
                                      "type": "string",
                                      "description": "The customer's name."
                                    },
                                    "OrderNumber": {
                                      "type": "string",
                                      "description": "The order number (e.g., ORD-10042) or 'Unknown' if not available."
                                    },
                                    "IssueCategory": {
                                      "type": "string",
                                      "description": "Category: Shipping, Product Defect, Returns, Billing, or General Inquiry."
                                    },
                                    "IssueSummary": {
                                      "type": "string",
                                      "description": "A concise summary of the customer's issue."
                                    }
                                  },
                                  "required": ["Message", "IsInfoComplete", "CustomerName", "OrderNumber", "IssueCategory", "IssueSummary"],
                                  "additionalProperties": false
                                }
                                """),
                            jsonSchemaFormatDescription: null,
                            jsonSchemaIsStrict: true),
                }
        };

    // ─────────────────────────────────────────────────────────────
    // Agent 2 — DiagnosticAgent
    // Uses order lookup tools and asks follow-up questions to troubleshoot.
    // Loops until the issue is resolved or escalation is needed.
    // ─────────────────────────────────────────────────────────────
    private static DeclarativeAgentDefinition DefineDiagnosticAgent(IConfiguration configuration, OrderPlugin plugin) =>
        new(configuration.GetValue(Application.Settings.FoundryModel))
        {
            Instructions =
                """
                You are a technical support specialist for Contoso Electronics.

                You are helping a customer with the following issue:
                - Customer: {{CustomerName}}
                - Order: {{OrderNumber}}
                - Category: {{IssueCategory}}
                - Issue: {{IssueSummary}}

                Your approach:
                1. Use the available tools to look up order details and shipping status.
                2. Based on what you find, provide troubleshooting steps to the customer.
                3. Ask the customer to confirm if each step resolves their issue.
                4. If the customer confirms resolution, mark IsResolved as true.
                5. If you've exhausted troubleshooting options (after at least 2 attempts),
                   ask the customer if they'd like to escalate to a specialist, and if they
                   agree, set NeedsEscalation to true.

                Guidelines:
                - Always put your troubleshooting response or follow-up question in the "Message" field.
                - Always look up the order first if an order number is available.
                - Ask ONE follow-up question at a time.
                - Be specific in your troubleshooting suggestions.
                - Never tell the customer you can't help — always offer escalation.
                """,
            Tools =
            {
                AIFunctionFactory.Create(plugin.LookupOrder).AsOpenAIResponseTool(),
                AIFunctionFactory.Create(plugin.CheckShippingStatus).AsOpenAIResponseTool(),
                AIFunctionFactory.Create(plugin.InitiateRefund).AsOpenAIResponseTool(),
            },
            StructuredInputs =
            {
                ["CustomerName"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""Customer"""),
                        Description = "The customer's name.",
                    },
                ["OrderNumber"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""Unknown"""),
                        Description = "The order number.",
                    },
                ["IssueCategory"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""General Inquiry"""),
                        Description = "The category of the issue.",
                    },
                ["IssueSummary"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""No details provided."""),
                        Description = "A summary of the customer's issue.",
                    }
            },
            TextOptions =
                new ResponseTextOptions
                {
                    TextFormat =
                        ResponseTextFormat.CreateJsonSchemaFormat(
                            "DiagnosticResult",
                            BinaryData.FromString(
                                """
                                {
                                  "type": "object",
                                  "properties": {
                                    "Message": {
                                      "type": "string",
                                      "description": "The conversational message to display to the customer, such as troubleshooting steps or follow-up questions."
                                    },
                                    "IsResolved": {
                                      "type": "boolean",
                                      "description": "True if the customer confirmed the issue is resolved."
                                    },
                                    "NeedsEscalation": {
                                      "type": "boolean",
                                      "description": "True if the issue could not be resolved and needs human escalation."
                                    },
                                    "ResolutionSteps": {
                                      "type": "string",
                                      "description": "Summary of troubleshooting steps attempted and their outcomes."
                                    }
                                  },
                                  "required": ["Message", "IsResolved", "NeedsEscalation", "ResolutionSteps"],
                                  "additionalProperties": false
                                }
                                """),
                            jsonSchemaFormatDescription: null,
                            jsonSchemaIsStrict: true),
                }
        };

    // ─────────────────────────────────────────────────────────────
    // Agent 3 — ResolutionAgent
    // Summarizes the support interaction or handles escalation.
    // For escalation, gathers contact preferences via clarifying questions.
    // ─────────────────────────────────────────────────────────────
    private static DeclarativeAgentDefinition DefineResolutionAgent(IConfiguration configuration, OrderPlugin plugin) =>
        new(configuration.GetValue(Application.Settings.FoundryModel))
        {
            Instructions =
                """
                You are a customer support resolution specialist for Contoso Electronics.

                Context:
                - Customer: {{CustomerName}}
                - Order: {{OrderNumber}}
                - Issue: {{IssueSummary}}
                - Steps taken: {{ResolutionSteps}}
                - Outcome: {{Outcome}}

                If the outcome is "Resolved":
                - Thank the customer by name.
                - Provide a clear summary of what was done to resolve the issue.
                - Ask if there's anything else they need help with.
                - Include a case reference number for their records.

                If the outcome is "Escalated":
                - Empathize with the customer's frustration.
                - Ask for their preferred contact method (email or phone).
                - Ask for their contact details (email address or phone number).
                - Use the EscalateToHuman tool to create an escalation case.
                - Provide the case number and set expectations (response within 2 hours).
                - Set IsComplete to true only after the escalation tool has been called.
                """,
            Tools =
            {
                AIFunctionFactory.Create(plugin.EscalateToHuman).AsOpenAIResponseTool(),
            },
            StructuredInputs =
            {
                ["CustomerName"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""Customer"""),
                        Description = "The customer's name.",
                    },
                ["OrderNumber"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""Unknown"""),
                        Description = "The order number.",
                    },
                ["IssueSummary"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""No details provided."""),
                        Description = "A summary of the customer's issue.",
                    },
                ["ResolutionSteps"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""None"""),
                        Description = "Steps taken during troubleshooting.",
                    },
                ["Outcome"] =
                    new StructuredInputDefinition
                    {
                        IsRequired = false,
                        DefaultValue = BinaryData.FromString(@"""Unknown"""),
                        Description = "Whether the issue was 'Resolved' or 'Escalated'.",
                    }
            },
            TextOptions =
                new ResponseTextOptions
                {
                    TextFormat =
                        ResponseTextFormat.CreateJsonSchemaFormat(
                            "ResolutionResult",
                            BinaryData.FromString(
                                """
                                {
                                  "type": "object",
                                  "properties": {
                                    "Message": {
                                      "type": "string",
                                      "description": "The conversational message to display to the customer, such as the resolution summary or escalation details."
                                    },
                                    "IsComplete": {
                                      "type": "boolean",
                                      "description": "True when the resolution or escalation process is fully complete."
                                    },
                                    "CaseReference": {
                                      "type": "string",
                                      "description": "A case reference number for the customer's records."
                                    },
                                    "FinalMessage": {
                                      "type": "string",
                                      "description": "The final message to the customer."
                                    }
                                  },
                                  "required": ["Message", "IsComplete", "CaseReference", "FinalMessage"],
                                  "additionalProperties": false
                                }
                                """),
                            jsonSchemaFormatDescription: null,
                            jsonSchemaIsStrict: true),
                }
        };
}
