<script lang="ts">
	import type { OrganizationDto } from '#lib/api/generated/index.ts';
	import { getOrganizationById, getOrganizationPagedList } from '#lib/api/organizationApi.ts';
	import AutocompleteCombobox, {
		type SelectOption
	} from '#lib/components/AutocompleteCombobox.svelte';

	interface Props {
		value: string | null;
		errors?: string[];
		hint?: string;
		required?: boolean;
		disabled?: boolean;
	}

	let {
		value = $bindable(null),
		errors = [],
		hint,
		required = false,
		disabled = false
	}: Props = $props();

	let organization = $state<OrganizationDto | null>(null);
	let searchResults: OrganizationDto[] = [];

	// Kun arvo muuttuu ulkopuolelta (esim. muokkaussivun data latautuu), haetaan nimi
	$effect(() => {
		const id = value;
		if (!id) {
			organization = null;
			return;
		}
		if (organization?.id === id) return;
		getOrganizationById(id).then((t) => {
			if (value === id) organization = t;
		});
	});

	function getSelected(): SelectOption | null {
		return organization ? { value: organization.id, label: organization.name } : null;
	}

	function setSelected(option: SelectOption | null) {
		organization = searchResults.find((t) => t.id === option?.value) ?? null;
		value = option?.value ?? null;
	}

	async function searchOrganizations(text: string): Promise<SelectOption[]> {
		const result = await getOrganizationPagedList({
			after: null,
			pageSize: 10,
			searchTerm: text || null
		});
		searchResults = result.items;
		return searchResults.map((t) => ({ value: t.id, label: t.name }));
	}
</script>

<AutocompleteCombobox
	bind:value={getSelected, setSelected}
	search={searchOrganizations}
	{errors}
	{hint}
	{required}
	{disabled}
/>
