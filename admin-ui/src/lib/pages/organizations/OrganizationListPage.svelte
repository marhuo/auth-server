<script lang="ts">
	import type { OrganizationDto } from '#lib/api/generated/index.js';
	import { getOrganizationPagedList } from '#lib/api/organizationApi.js';
	import CompactPagination from '#lib/components/CompactPagination.svelte';
	import { PagedList } from '#lib/models/PagedList.svelte.js';
	import { formatIsoDateTime } from '#lib/utils/dateUtils.ts';
	import { resolve } from '$app/paths';
	import Icon from '@iconify/svelte';

	const list = new PagedList<OrganizationDto>(getOrganizationPagedList);
	list.load();
</script>

<svelte:head>
	<title>Organisaatiot</title>
</svelte:head>
<div class="card border border-base-300">
	<div class="card-body">
		<div class="mb-4 card-title">
			<h1>Organisaatiot</h1>
		</div>
		<div class="flex items-center justify-between gap-4">
			<label class="input w-full max-w-sm">
				<Icon icon="ic:outline-search" width="18" class="opacity-50" />
				<input
					type="search"
					placeholder="Hae"
					value={list.searchTerm}
					oninput={(e) => list.setSearchTerm(e.currentTarget.value)}
				/>
			</label>

			<a href={resolve('/organizations/create')} class="btn btn-ghost btn-sm">
				<Icon icon="ic:baseline-add" width="18" />
				Lisää uusi
			</a>
		</div>

		<table class="table">
			<thead>
				<tr>
					<th>Nimi</th>
					<th>Ensimmäinen kirjautuminen</th>
				</tr>
			</thead>
			<tbody>
				{#each list.items as organization (organization.id)}
					<tr class="hover:bg-base-200">
						<td>
							<a href={resolve('/organizations/[id]', { id: organization.id })} class="link"
								>{organization.name}</a
							>
						</td>
						<td>
							{#if organization.firstSignInAt}
								{formatIsoDateTime(organization.firstSignInAt)}
							{:else}
								<span class="badge badge-soft badge-sm badge-warning">Ei koskaan</span>
							{/if}
						</td>
					</tr>
				{/each}
			</tbody>
		</table>

		<CompactPagination {list} />
	</div>
</div>
