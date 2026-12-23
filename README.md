# Blackbird.io Drupal

Blackbird is the new automation backbone for the language technology industry. Blackbird provides enterprise-scale automation and orchestration with a simple no-code/low-code platform. Blackbird enables ambitious organizations to identify, vet and automate as many processes as possible. Not just localization workflows, but any business and IT process. This repository represents an application that is deployable on Blackbird and usable inside the workflow editor.

## Introduction

<!-- begin docs -->

The Drupal integration uses the Translation Management Tool (TMGMT). One translation job can contain fields from one or more Drupal items.

## TMGMT Blackbird module

Install and configure the [TMGMT Blackbird module](https://git.drupalcode.org/project/tmgmt_blackbird) on your Drupal site. The module exposes translation jobs to Blackbird and receives translated job content.

### Requirements

The module supports Drupal 10.3 or later in the Drupal 10 series and Drupal 11. It requires [Translation Management Tool (TMGMT)](https://www.drupal.org/project/tmgmt) 1.18 or later in the 1.x series and PHP 8.1 or later. Use the higher minimum required by your Drupal and TMGMT releases.

### Installation

Install the module as a contributed Drupal module. See [Installing contributed modules](https://www.drupal.org/docs/extending-drupal/installing-modules) for Drupal instructions.

### Configuration

Go to `/admin/tmgmt/translators` and configure the `Blackbird` translator.

- Copy the translator API key. The same key is required when creating the Blackbird connection.
- Enable **Auto accept finished translations** if completed translations should be accepted without manual review.

## Translation workflow

A TMGMT job is the content unit used by blueprint actions. Its Job ID becomes the unique content ID, and its target language becomes the content variant.

1. Create a TMGMT translation job in Drupal and select Blackbird translator.
2. Start the bird with **On translation job requested**. Requested jobs remain unprocessed until Blackbird accepts them.
3. Pass the Job ID from the event to **Download job content**. Download accepts job by default after file reaches file manager.
4. Translate the downloaded content.
5. Pass the translated content and job target language to **Upload job content**.

For multi-language checkout, select all target languages in Drupal and leave **Submit all translation jobs to Blackbird** checked. One submission creates one unprocessed TMGMT job per target language; each matching job starts its own flight.

## Connecting

1. Open **Apps**, search for **Drupal**, and select **Add connection**.
2. Enter a connection name.
3. Choose **API key** to use the default `/jsonapi` path or **API key (custom JSON:API path)** if your site uses a different path.
4. Enter Drupal **Base URL**, for example `https://drupal.example.com`, and the **API key** copied from the Blackbird translator configuration.
5. For the custom connection type, enter the site-relative **JSON:API path**, for example `/custom-api`.
6. Select **Connect** and verify that the connection succeeds.

![connection](./image/README/connecting.png)

## Actions

### Jobs

- **Search jobs**: Search translation jobs using optional filters. Without state, returns unprocessed jobs awaiting acceptance.
    Advanced settings:
  - **State**: Filter jobs by unprocessed, active, rejected, completed, or aborted state. Defaults to unprocessed jobs.
  - **Target language**: Filter jobs by target language.
  - **Created after**: Filter jobs created on or after the selected date and time.
  - **Note contains**: Filter jobs whose provider note contains supplied text, regardless of case.
- **Download job content**: Download assembled content from a translation job.
    Advanced settings:
  - **File format**: Select `Original` to download content without interoperability metadata. Default output includes metadata and stable field keys needed for content roundtrip.
  - **Accept job**: Accept job after downloaded file reaches file manager. Defaults to `true`.
  - **Note**: Set optional provider note after downloaded file reaches file manager. Maximum 255 characters; empty string clears existing note.
- **Upload job content**: Upload translated content to a translation job and output content with updated target metadata. **Content** and **Target language** are required. Target language must match the job configuration. Supports content produced from HTML, XLIFF 1, or XLIFF 2 workflows.
    Advanced settings:
  - **Job ID**: Override the Job ID embedded in the content. Leave empty when the content still contains its original Job ID.
- **Accept job**: Accept unprocessed translation job and move it to active state. Repeated requests for active job are idempotent.
- **Get job note**: Get provider note shown under **Provider information** on translation job page.
- **Set job note**: Set provider note shown under **Provider information**. Maximum 255 characters; empty string clears note.
- **Reject job**: Reject active translation job and record supplied reason in Drupal. Repeated rejection requests for same rejected job are idempotent.
- **Get job items**: Get details about the items in the job. This includes content type and source URL.

### Nodes (Beta)

- **Search nodes** lists accessible nodes across JSON:API content types, with optional content type and title filters. It returns numeric Node IDs for the node actions.
- **Find node** finds one node by exact title, optionally restricted by content type. Duplicate matches return an error.

Enable Drupal core JSON:API for search and find node actions. Results depend on JSON:API access permissions. Searches read all accessible pages and may take time on large sites unless filter by update is used.

- **Get node (Beta)** returns metadata for the node’s default revision by numeric **Node ID**.
- **Download node content (Beta)** exports one locale of a **Node ID** as HTML, including text in nested Paragraphs. **Source language** defaults to the node’s original language.
- **Upload node content (Beta)** updates node content directly in Drupal without translation job workflows, by default it creates a node draft.

When working with sources app retries rate-limit responses, HTTP 504 responses, and `409 concurrent_write` responses. For a field or reference conflict, review the submitted field in Drupal. For HTTP 504, verify the target revision or latest draft before retrying.

## Events

### Translation jobs

- **On translation job requested**: Triggered when a translation job is requested and outputs its metadata. Each job starts its own flight.
    Advanced settings:
  - **Target languages**: Trigger only for jobs with selected target languages.
- **On job status changed**: Triggered when the status of a translation job changes or a new unprocessed job appears, and outputs its previous and current status. Each job starts its own flight. **Statuses** is required; select unprocessed, active, rejected, completed, or aborted.
    Advanced settings:
  - **Job ID**: Trigger only for selected job.
  - **Job label contains**: Trigger only when job label contains supplied text.

## Error handling

Errors include the status code and message returned by Drupal where available. Confirm the Job ID, target language, API key, and connection Base URL before retrying.

## Feedback

Share feedback through [Blackbird support channels](https://www.blackbird.io/) or create an issue in this repository.

<!-- end docs -->
