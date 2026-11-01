<script>
	import OrganizationDetailsPage from '#lib/pages/organizations/OrganizationDetailsPage.svelte';
	import { page } from '$app/state';
</script>

{#if page.params.id}
	{#key page.params.id}
		<OrganizationDetailsPage />
	{/key}
{/if}
