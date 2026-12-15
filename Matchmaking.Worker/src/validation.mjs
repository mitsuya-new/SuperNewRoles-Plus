export function validateRoom(input) {
  if (!input || typeof input !== 'object' || Array.isArray(input)) throw new Error('Invalid room');
  const title = input.title;
  if (typeof title !== 'string' || !title.trim() || title.length > 48 || /[<>\u0000-\u001f]/.test(title)) throw new Error('Invalid title');
  for (const key of ['gameId', 'players', 'maxPlayers', 'mapId', 'port']) {
    if (!Number.isInteger(input[key])) throw new Error(`Invalid ${key}`);
  }
  if (!input.gameId || input.gameId < -2147483648 || input.gameId > 2147483647) throw new Error('Invalid gameId');
  if (input.maxPlayers < 2 || input.maxPlayers > 15 || input.players < 1 || input.players > input.maxPlayers) throw new Error('Invalid players');
  if (input.mapId < 0 || input.mapId > 64 || input.port < 1 || input.port > 65535) throw new Error('Invalid map or port');
  if (!['Asia', 'NorthAmerica', 'Europe', 'Custom'].includes(input.region)) throw new Error('Invalid region');
  const state = input.state ?? 'Lobby';
  if (!['Lobby', 'Started'].includes(state)) throw new Error('Invalid state');
  for (const key of ['modVersion', 'mode']) {
    if (typeof input[key] !== 'string' || !/^[\p{L}\p{N} .+_-]{1,40}$/u.test(input[key])) throw new Error(`Invalid ${key}`);
  }
  let matchmaker = '';
  if (input.region === 'Custom') {
    let url;
    try { url = new URL(input.matchmaker); }
    catch { throw new Error('Invalid matchmaker'); }
    if (url.protocol !== 'https:' || url.username || url.password || url.pathname !== '/' || url.search || url.hash) throw new Error('Invalid matchmaker');
    const host = url.hostname.toLowerCase();
    if (!/^[a-z0-9-]+(?:\.[a-z0-9-]+)+$/.test(host) || /(?:^|\.)(?:localhost|local|internal)$/.test(host) || /^\d+\.\d+\.\d+\.\d+$/.test(host)) throw new Error('Invalid matchmaker host');
    matchmaker = url.origin;
  }
  return { title: title.trim(), gameId: input.gameId, players: input.players, maxPlayers: input.maxPlayers,
    mapId: input.mapId, port: input.port, region: input.region, matchmaker, modVersion: input.modVersion, mode: input.mode, state };
}
